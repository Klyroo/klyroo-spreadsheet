namespace Klyroo.Spreadsheet;

// Submitting: batches go to the host one after the other, and what the host accepted is recorded batch by batch, so a failure
// or a cancellation in the middle never makes a retry send the accepted rows again.
public abstract partial class SpreadsheetImporter
{
    private readonly HashSet<int> _accepted = [];
    private CancellationTokenSource? _submitCts;

    /// <summary>The <see cref="SpreadsheetRow.Index"/> of every row a batch sent by <see cref="SubmitAsync"/> or <see cref="RetryRejectedAsync"/> got accepted. It survives a failed or cancelled submit and is what a retry leaves out. A new file, sheet or header row, and <see cref="ResetSubmit"/>, empty it.</summary>
    public IReadOnlySet<int> AcceptedRowIndexes => _accepted;

    /// <summary>The rows whose index is in <see cref="AcceptedRowIndexes"/>, in row order, as the importer currently sees them.</summary>
    public IReadOnlyList<SpreadsheetRow> AcceptedRows => _accepted.Where(i => i >= 0 && i < _rowArr.Length).Order().Select(i => _rowArr[i]).ToList();

    /// <summary>The importable rows that no accepted batch has covered: what the next <see cref="SubmitAsync"/> sends.</summary>
    public IReadOnlyList<SpreadsheetRow> PendingRows
    {
        get
        {
            if (ImportableCount == 0) return [];
            if (_accepted.Count == 0) return ImportableRows;
            var list = new List<SpreadsheetRow>(Math.Max(0, ImportableCount - _accepted.Count));
            foreach (var row in _rowArr)
            {
                if (row.Importable && !_accepted.Contains(row.Index)) list.Add(row);
            }
            return list;
        }
    }

    /// <summary>The number of rows the next <see cref="SubmitAsync"/> sends (equals <c>PendingRows.Count</c>), counted without building the list.</summary>
    public int PendingCount
    {
        get
        {
            if (_accepted.Count == 0) return ImportableCount;
            var count = 0;
            foreach (var row in _rowArr)
            {
                if (row.Importable && !_accepted.Contains(row.Index)) count++;
            }
            return count;
        }
    }

    /// <summary>
    /// Sends every importable row that was not accepted yet to the schema's submit callback in batches of
    /// <see cref="SpreadsheetSchema.BatchSize"/>. It first calls the column's create-option callback once for each value
    /// answered with Create, then runs the async checks of <see cref="ValidateAsync"/> when <see cref="NeedsAsyncValidation"/> (rows the checks flag with an error are left out of the send and shown as invalid).
    /// Rejected rows are kept as errors on their row. Calling it again after a failure or a cancellation resumes: the rows already accepted are not sent twice.
    /// An exception from a callback is caught and the status becomes <see cref="SpreadsheetSubmitStatus.Error"/> (<see cref="SubmitError"/> holds the text of a <see cref="SpreadsheetUserMessageException"/>, the others go to <see cref="Logger"/>); a cancellation the host throws on its own is not caught; a cancellation ends in <see cref="SpreadsheetSubmitStatus.Cancelled"/>.
    /// When the schema has a rollback callback (<see cref="SpreadsheetSchema{TRow}.OnRollbackAsync"/>) and the submit stops after saving some batches, that callback runs before the submit ends.
    /// Does nothing while a submit is running or when <see cref="CanSubmit"/> is <see langword="false"/>.
    /// </summary>
    /// <param name="cancellationToken">Cancels the submit. The batch in flight is cancelled through the token given to the submit callback and counts as not accepted. <see cref="CancelSubmit"/> does the same.</param>
    /// <returns>What was sent, saved and refused, per batch, once the submit has finished, failed or been cancelled. Also kept in <see cref="LastSubmitReport"/>. A report without a batch when there was nothing to do.</returns>
    public async Task<SpreadsheetSubmitReport> SubmitAsync(CancellationToken cancellationToken = default)
    {
        if (SubmitStatus == SpreadsheetSubmitStatus.Running || !CanSubmit) return new SpreadsheetSubmitReport { Status = SubmitStatus };
        return await SendRowsAsync(() => PendingRows, cancellationToken);
    }

    /// <summary>Sends again the rows the server rejected, that are still importable. The rejection issues are cleared before the send. Does nothing while a submit is running or when nothing was rejected.</summary>
    /// <param name="cancellationToken">Cancels the retry, like for <see cref="SubmitAsync"/>.</param>
    /// <returns>What the retry sent, saved and refused, as for <see cref="SubmitAsync"/>.</returns>
    public async Task<SpreadsheetSubmitReport> RetryRejectedAsync(CancellationToken cancellationToken = default)
    {
        if (SubmitStatus == SpreadsheetSubmitStatus.Running || _serverRejections.Count == 0 || !CanSend) return new SpreadsheetSubmitReport { Status = SubmitStatus };
        var rejectedIndexes = _serverRejections.Keys.ToHashSet();
        _serverRejections.Clear();
        RefinalizeRows(rejectedIndexes);
        return await SendRowsAsync(() => PendingRows.Where(r => rejectedIndexes.Contains(r.Index)).ToList(), cancellationToken);
    }

    /// <summary>
    /// Removes again every row of <see cref="AcceptedRowIndexes"/> through the rollback callback of the schema (<see cref="SpreadsheetSchema{TRow}.OnRollbackAsync"/>): an Undo of the import, or another try after a rollback that failed.
    /// When the callback finishes, the rows count as not imported and <see cref="SubmitStatus"/> goes back to <see cref="SpreadsheetSubmitStatus.Idle"/>. When it throws or is cancelled, the rows stay accepted, the status is what it was, and the exception goes to <see cref="Logger"/>.
    /// Does nothing while a submit is running, when no row is accepted or when the schema has no rollback callback.
    /// </summary>
    /// <param name="cancellationToken">Given to the callback.</param>
    /// <returns>What became of the rollback, <see cref="SpreadsheetRollbackStatus.None"/> when there was nothing to do.</returns>
    public async Task<SpreadsheetRollbackStatus> RollbackAsync(CancellationToken cancellationToken = default)
    {
        if (SubmitStatus == SpreadsheetSubmitStatus.Running || _accepted.Count == 0 || !Schema.HasRollback) return SpreadsheetRollbackStatus.None;
        var previous = SubmitStatus;
        SubmitStatus = SpreadsheetSubmitStatus.Running;     // the rows are locked while the callback reads them
        Changed?.Invoke();
        var status = await RunRollbackAsync(_accepted, cancellationToken);
        SubmitStatus = previous;
        if (status == SpreadsheetRollbackStatus.Done)
        {
            SubmitStatus = SpreadsheetSubmitStatus.Idle;
            SubmitError = null;
        }
        if (LastSubmitReport is { } report)
        {
            LastSubmitReport = report with { Rollback = status, Batches = status == SpreadsheetRollbackStatus.Done ? RolledBack(report.Batches) : report.Batches };
        }
        Changed?.Invoke();
        return status;
    }

    // Gives rows to the rollback callback. They leave the accepted ones only when it finished: a row that may still be stored is never sent again.
    private async Task<SpreadsheetRollbackStatus> RunRollbackAsync(IEnumerable<int> rowIndexes, CancellationToken cancellationToken)
    {
        var indexes = rowIndexes.Order().ToList();
        try
        {
            await Schema.RollbackRowsAsync(indexes.Select(i => _rowArr[i]).ToList(), cancellationToken);
        }
        catch (Exception ex)
        {
            var cancelled = ex is OperationCanceledException;
            if (Logger is { } logger) SpreadsheetLog.RollbackFailed(logger, cancelled, indexes.Count, ex);
            return cancelled ? SpreadsheetRollbackStatus.Cancelled : SpreadsheetRollbackStatus.Failed;
        }
        _accepted.ExceptWith(indexes);
        SubmitDone = 0;
        return SpreadsheetRollbackStatus.Done;
    }

    private static SpreadsheetBatchResult[] RolledBack(IReadOnlyList<SpreadsheetBatchResult> batches) =>
        [.. batches.Select(b => b.Outcome == SpreadsheetBatchOutcome.Saved && b.SavedRowIndexes.Count > 0 ? b with { Outcome = SpreadsheetBatchOutcome.RolledBack } : b)];

    /// <summary>Asks the running submit to stop before its next batch and cancels the batch in flight. The rows accepted so far stay accepted, and <see cref="SubmitAsync"/> resumes with the rest; with a rollback callback (<see cref="SpreadsheetSchema{TRow}.OnRollbackAsync"/>), they are removed first, which this method does not cancel. Does nothing when no submit is running.</summary>
    public void CancelSubmit() => _submitCts?.Cancel();

    /// <summary>Forgets what was accepted and rejected, and returns <see cref="SubmitStatus"/> to <see cref="SpreadsheetSubmitStatus.Idle"/>, so the next <see cref="SubmitAsync"/> sends every importable row again. Does nothing while a submit is running.</summary>
    public void ResetSubmit()
    {
        if (SubmitStatus == SpreadsheetSubmitStatus.Running) return;
        var rejected = _serverRejections.Keys.ToList();
        ResetSubmitState();
        RefinalizeRows(rejected);
        Changed?.Invoke();
    }

    // Empties the submit bookkeeping. Used when the rows themselves change meaning (a new file, sheet or header row).
    private void ResetSubmitState()
    {
        if (SubmitStatus != SpreadsheetSubmitStatus.Running) SubmitStatus = SpreadsheetSubmitStatus.Idle;
        _accepted.Clear();
        _serverRejections.Clear();
        SubmitDone = 0;
        SubmitTotal = 0;
        SubmitError = null;
        LastSubmitReport = null;
    }

    private async Task<SpreadsheetSubmitReport> SendRowsAsync(Func<IReadOnlyList<SpreadsheetRow>> selectRows, CancellationToken external)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(external);
        _submitCts = cts;
        var token = cts.Token;
        SubmitStatus = SpreadsheetSubmitStatus.Running;
        SubmitDone = 0;
        SubmitTotal = 0;
        SubmitError = null;
        LastSubmitReport = null;
        Changed?.Invoke();

        var touched = new HashSet<int>();
        var batches = new List<SpreadsheetBatchResult>();
        int[]? inFlight = null;
        var rollback = SpreadsheetRollbackStatus.None;
        SpreadsheetSubmitReport report;

        // The submit stops: the batch in flight gets its outcome, and what the earlier ones saved is removed when the schema asks for it.
        async Task StopAsync(SpreadsheetBatchOutcome outcome)
        {
            if (inFlight is not null) batches.Add(new SpreadsheetBatchResult(batches.Count + 1, outcome, inFlight, [], []));
            var saved = batches.SelectMany(b => b.SavedRowIndexes).ToList();
            if (!Schema.HasRollback || saved.Count == 0) return;
            // Not the token of the submit, which is often what stopped it. The caller's still counts when it is not.
            rollback = await RunRollbackAsync(saved, external.IsCancellationRequested ? CancellationToken.None : external);
            if (rollback == SpreadsheetRollbackStatus.Done) batches = [.. RolledBack(batches)];
        }

        try
        {
            // Step 1: create the new options once each. The returned option becomes a Map answer, so the rows carry
            // its value and a later send does not create it again.
            await CreateAnsweredOptionsAsync(token);

            // Step 2: the async checks, so the rows sent are the ones that passed them.
            if (AsyncChecksPending)
            {
                await ValidateCoreAsync(token, rethrow: true);
            }

            var rowsToSend = selectRows();
            SubmitTotal = rowsToSend.Count;
            Changed?.Invoke();

            // Step 3: send in batches, recording each batch as soon as the host has answered.
            var batchSize = Schema.BatchSize > 0 ? Schema.BatchSize : Math.Max(1, rowsToSend.Count);
            for (var offset = 0; offset < rowsToSend.Count; offset += batchSize)
            {
                token.ThrowIfCancellationRequested();
                var batch = rowsToSend.Skip(offset).Take(batchSize).ToList();
                IReadOnlyList<SpreadsheetRejectedRow>? rejected = null;
                inFlight = [.. batch.Select(r => r.Index)];
                if (Schema.HasSubmit)
                {
                    rejected = await Schema.SubmitBatchAsync(batch, token);
                }

                var batchIndexes = inFlight.ToHashSet();
                var rejectedIndexes = rejected is { Count: > 0 } ? rejected.Select(r => r.RowIndex).Where(batchIndexes.Contains).ToHashSet() : [];
                foreach (var row in batch)
                {
                    if (!rejectedIndexes.Contains(row.Index)) _accepted.Add(row.Index);
                }
                foreach (var rej in rejected ?? [])
                {
                    if (!batchIndexes.Contains(rej.RowIndex)) continue;     // a refusal for a row that was not in this batch is ignored
                    if (!_serverRejections.TryGetValue(rej.RowIndex, out var list))
                    {
                        list = [];
                        _serverRejections[rej.RowIndex] = list;
                    }
                    list.Add(new SpreadsheetRowIssue(rej.Field, "server", SpreadsheetIssueLevel.Error, rej.Message));
                    touched.Add(rej.RowIndex);
                }

                batches.Add(new SpreadsheetBatchResult(
                    batches.Count + 1,
                    SpreadsheetBatchOutcome.Saved,
                    inFlight,
                    [.. inFlight.Where(i => !rejectedIndexes.Contains(i))],
                    [.. (rejected ?? []).Where(rej => batchIndexes.Contains(rej.RowIndex))]));
                inFlight = null;

                SubmitDone = Math.Min(rowsToSend.Count, offset + batch.Count);
                Changed?.Invoke();
            }

            SubmitStatus = SpreadsheetSubmitStatus.Done;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            await StopAsync(SpreadsheetBatchOutcome.Cancelled);
            SubmitStatus = SpreadsheetSubmitStatus.Cancelled;
        }
        catch (OperationCanceledException)
        {
            // Not from the token of this submit: the host's own cancellation is not caught, but the submit is over.
            await StopAsync(SpreadsheetBatchOutcome.Failed);
            SubmitStatus = SpreadsheetSubmitStatus.Error;
            throw;
        }
        catch (Exception ex)
        {
            SubmitError = ex is SpreadsheetUserMessageException ? ex.Message : null;
            if (Logger is { } logger) SpreadsheetLog.SubmitFailed(logger, ex);
            await StopAsync(SpreadsheetBatchOutcome.Failed);
            SubmitStatus = SpreadsheetSubmitStatus.Error;
        }
        finally
        {
            _submitCts = null;
            RefinalizeRows(touched);
            LastSubmitReport = report = new SpreadsheetSubmitReport { Status = SubmitStatus, TotalCount = SubmitTotal, Batches = batches, Rollback = rollback };
            Changed?.Invoke();
        }
        return report;
    }

    // Runs the create-option callback for each value answered with Create, and records the returned option as a Map answer.
    private async Task CreateAnsweredOptionsAsync(CancellationToken cancellationToken)
    {
        var affectedRows = new HashSet<int>();
        string? singleFieldKey = null;
        var multipleFields = false;
        var created = false;
        try
        {
            foreach (var q in _questions.Where(q => q.Answer?.Action == SpreadsheetValueAnswerAction.Create).ToList())
            {
                var col = Schema.Columns.FirstOrDefault(c => c.Key == q.FieldKey);
                if (col is null || !col.CanCreateOption) continue;
                var option = await col.CreateOptionAsync(q.RawValue, cancellationToken);
                var value = string.IsNullOrEmpty(option?.Value) ? q.RawValue : option.Value;
                _valueAnswers[q.Id] = new SpreadsheetValueAnswer(SpreadsheetValueAnswerAction.Map, value, option?.Label ?? value);
                affectedRows.UnionWith(q.RowIndexes);
                if (singleFieldKey is null) singleFieldKey = q.FieldKey;
                else if (!string.Equals(singleFieldKey, q.FieldKey, StringComparison.Ordinal)) multipleFields = true;
                created = true;
            }
        }
        finally
        {
            if (created)
            {
                if (!multipleFields && singleFieldKey is not null)
                {
                    ReparseColumn(affectedRows, singleFieldKey, alwaysRebuildQuestions: true);
                }
                else
                {
                    ReparseRows(affectedRows, alwaysRebuildQuestions: true);
                }
            }
        }
    }
}
