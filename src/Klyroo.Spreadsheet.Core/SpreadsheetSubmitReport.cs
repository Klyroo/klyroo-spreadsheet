namespace Klyroo.Spreadsheet;

/// <summary>What became of one batch of a submit.</summary>
public enum SpreadsheetBatchOutcome
{
    /// <summary>The submit callback answered: the rows it did not refuse are saved.</summary>
    Saved,
    /// <summary>The submit callback threw. The importer counts none of its rows as saved; what the server kept of them is up to the callback.</summary>
    Failed,
    /// <summary>The submit was cancelled while the callback was running. The importer counts none of its rows as saved, because it cannot know whether the server finished.</summary>
    Cancelled,
    /// <summary>The batch was saved, then <see cref="SpreadsheetSchema{TRow}.OnRollbackAsync"/> removed it again.</summary>
    RolledBack,
}

/// <summary>What became of the rollback of a submit. See <see cref="SpreadsheetSchema{TRow}.OnRollbackAsync"/>.</summary>
public enum SpreadsheetRollbackStatus
{
    /// <summary>No rollback ran: the submit was not stopped, no batch was saved before it stopped, or the schema has no rollback callback.</summary>
    None,
    /// <summary>The callback finished. The rows count as not imported, and the next submit sends them again.</summary>
    Done,
    /// <summary>The callback threw. The importer cannot know what it removed, so the rows stay accepted and are not sent again. <see cref="SpreadsheetImporter.RollbackAsync"/> tries again.</summary>
    Failed,
    /// <summary>The callback was cancelled. The rows stay accepted, as for <see cref="Failed"/>.</summary>
    Cancelled,
}

/// <summary>One batch of a <see cref="SpreadsheetSubmitReport"/>. Rows are named by their <see cref="SpreadsheetRow.Index"/>.</summary>
/// <param name="Number">The 1-based position of the batch in the submit.</param>
/// <param name="Outcome">What became of the batch.</param>
/// <param name="SentRowIndexes">The rows given to the submit callback.</param>
/// <param name="SavedRowIndexes">The rows the callback accepted. Empty unless <paramref name="Outcome"/> is <see cref="SpreadsheetBatchOutcome.Saved"/>, or <see cref="SpreadsheetBatchOutcome.RolledBack"/>, where they are the rows that were removed again.</param>
/// <param name="Rejected">The refusals the callback returned for rows of the batch. A row can have several.</param>
public sealed record SpreadsheetBatchResult(
    int Number,
    SpreadsheetBatchOutcome Outcome,
    IReadOnlyList<int> SentRowIndexes,
    IReadOnlyList<int> SavedRowIndexes,
    IReadOnlyList<SpreadsheetRejectedRow> Rejected);

/// <summary>What one <see cref="SpreadsheetImporter.SubmitAsync"/> or <see cref="SpreadsheetImporter.RetryRejectedAsync"/> did, batch by batch. It counts that submit only; <see cref="SpreadsheetImporter.ImportedCount"/> counts every submit of the file.</summary>
public sealed record SpreadsheetSubmitReport
{
    /// <summary>How the submit ended: <see cref="SpreadsheetSubmitStatus.Done"/>, <see cref="SpreadsheetSubmitStatus.Error"/> or <see cref="SpreadsheetSubmitStatus.Cancelled"/>. When there was nothing to send, or a submit was already running, no batch is listed and this is the <see cref="SpreadsheetImporter.SubmitStatus"/> of the importer at that time.</summary>
    public SpreadsheetSubmitStatus Status { get; init; }

    /// <summary>How many rows the submit had to send. It is more than <see cref="SentCount"/> when the submit stopped before the last batch.</summary>
    public int TotalCount { get; init; }

    /// <summary>The batches given to the submit callback, in order. A batch the submit never reached is not listed.</summary>
    public IReadOnlyList<SpreadsheetBatchResult> Batches { get; init; } = [];

    /// <summary>What became of the rollback, when the submit stopped after saving some batches.</summary>
    public SpreadsheetRollbackStatus Rollback { get; init; }

    /// <summary>How many rows were given to the submit callback, whatever became of them.</summary>
    public int SentCount => Batches.Sum(b => b.SentRowIndexes.Count);

    /// <summary>How many rows are saved: accepted by the callback, and not removed by the rollback.</summary>
    public int SavedCount => Batches.Sum(b => b.Outcome == SpreadsheetBatchOutcome.Saved ? b.SavedRowIndexes.Count : 0);

    /// <summary>How many rows the callback refused.</summary>
    public int RejectedCount => Batches.Sum(b => b.Rejected.Select(r => r.RowIndex).Distinct().Count());
}
