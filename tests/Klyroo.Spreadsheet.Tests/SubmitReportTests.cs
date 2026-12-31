using Bunit;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Klyroo.Spreadsheet.Tests;

// What a submit reports, and the rollback of an import that is all or nothing.
[PinCulture]
public sealed class SubmitReportTests : SpreadsheetComponentTests
{
    public SubmitReportTests()
    {
        Services.AddKlyrooSpreadsheet();
    }

    private sealed class Capture : ILogger
    {
        public List<(LogLevel Level, string Text, Exception? Error)> Entries { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception), exception));
    }

    private static CancellationToken Token => Xunit.TestContext.Current.CancellationToken;

    // A server that stores names, two rows per batch, and can fail on a batch.
    private sealed class Server
    {
        public List<string> Stored { get; } = [];
        public List<int[]> RollbackCalls { get; } = [];
        public Func<IReadOnlyList<SpreadsheetRow<ImportRow>>, CancellationToken, Task<IReadOnlyList<SpreadsheetRejectedRow>?>>? BeforeSave { get; set; }
        public Func<CancellationToken, Task>? OnRollback { get; set; }

        public async Task<IReadOnlyList<SpreadsheetRejectedRow>?> SaveAsync(IReadOnlyList<SpreadsheetRow<ImportRow>> rows, CancellationToken token)
        {
            var refused = BeforeSave is { } before ? await before(rows, token) : null;
            Stored.AddRange(rows.Where(r => refused?.Any(x => x.RowIndex == r.Index) != true).Select(r => r.Value.Name!));
            return refused;
        }

        public async Task RollbackAsync(IReadOnlyList<SpreadsheetRow<ImportRow>> rows, CancellationToken token)
        {
            RollbackCalls.Add([.. rows.Select(r => r.Index)]);
            if (OnRollback is { } act) await act(token);
            foreach (var row in rows) Stored.Remove(row.Value.Name!);
        }
    }

    private static SpreadsheetImporter<ImportRow> NewImporter(Server server, bool rollback = true, int rows = 6)
    {
        var importer = new SpreadsheetImporter<ImportRow>(SpreadsheetSchema.For<ImportRow>(s =>
        {
            s.BatchSize = 2;
            s.Column(r => r.Name);
            s.OnSubmitAsync = server.SaveAsync;
            if (rollback) s.OnRollbackAsync = server.RollbackAsync;
        }));
        importer.LoadText("Name\n" + string.Join('\n', Enumerable.Range(0, rows).Select(i => $"row{i}")), "names.csv");
        return importer;
    }

    private static Func<IReadOnlyList<SpreadsheetRow<ImportRow>>, CancellationToken, Task<IReadOnlyList<SpreadsheetRejectedRow>?>> FailOn(int index, Func<Exception>? error = null) =>
        (rows, _) => rows.Any(r => r.Index == index)
            ? throw (error?.Invoke() ?? new InvalidOperationException("down"))
            : Task.FromResult<IReadOnlyList<SpreadsheetRejectedRow>?>(null);

    [Fact]
    public async Task The_report_says_what_each_batch_sent_saved_and_refused()
    {
        var server = new Server
        {
            BeforeSave = (rows, _) => Task.FromResult<IReadOnlyList<SpreadsheetRejectedRow>?>(rows[0].Index == 2
                ? [new(3, "Taken", "Name"), new(3, "Too long", "Name"), new(99, "Not in this batch")]
                : null),
        };
        var importer = NewImporter(server, rows: 5);
        Assert.Null(importer.LastSubmitReport);

        var report = await importer.SubmitAsync(Token);

        Assert.Same(report, importer.LastSubmitReport);
        Assert.Equal(SpreadsheetSubmitStatus.Done, report.Status);
        Assert.Equal((5, 5, 4, 1), (report.TotalCount, report.SentCount, report.SavedCount, report.RejectedCount));
        Assert.Equal(SpreadsheetRollbackStatus.None, report.Rollback);
        Assert.Equal([1, 2, 3], report.Batches.Select(b => b.Number));
        Assert.All(report.Batches, b => Assert.Equal(SpreadsheetBatchOutcome.Saved, b.Outcome));
        Assert.Equal([2, 3], report.Batches[1].SentRowIndexes);
        Assert.Equal([2], report.Batches[1].SavedRowIndexes);
        Assert.Equal(["Taken", "Too long"], report.Batches[1].Rejected.Select(r => r.Message));
        Assert.Equal([4], report.Batches[2].SentRowIndexes);

        // The retry reports itself, not the whole import.
        server.BeforeSave = null;
        var retry = await importer.RetryRejectedAsync(Token);
        Assert.Equal((1, 1, 1, 0), (retry.TotalCount, retry.SentCount, retry.SavedCount, retry.RejectedCount));
        Assert.Equal(5, importer.ImportedCount);
    }

    [Fact]
    public async Task Without_a_rollback_callback_a_failure_reports_the_batch_that_failed_and_keeps_the_others()
    {
        var importer = NewImporter(new Server { BeforeSave = FailOn(2) }, rollback: false);

        var report = await importer.SubmitAsync(Token);

        Assert.Equal(SpreadsheetSubmitStatus.Error, report.Status);
        Assert.Equal([SpreadsheetBatchOutcome.Saved, SpreadsheetBatchOutcome.Failed], report.Batches.Select(b => b.Outcome));
        Assert.Equal([2, 3], report.Batches[1].SentRowIndexes);
        Assert.Empty(report.Batches[1].SavedRowIndexes);
        Assert.Equal((6, 4, 2), (report.TotalCount, report.SentCount, report.SavedCount));
        Assert.Equal(SpreadsheetRollbackStatus.None, report.Rollback);
        Assert.Equal(2, importer.ImportedCount);
        Assert.Equal(SpreadsheetRollbackStatus.None, await importer.RollbackAsync(Token));
    }

    [Fact]
    public async Task A_submit_with_nothing_to_do_returns_an_empty_report_and_keeps_the_last_one()
    {
        var importer = NewImporter(new Server());
        var first = await importer.SubmitAsync(Token);

        var second = await importer.SubmitAsync(Token);
        Assert.Empty(second.Batches);
        Assert.Equal(SpreadsheetSubmitStatus.Done, second.Status);
        Assert.Empty((await importer.RetryRejectedAsync(Token)).Batches);
        Assert.Same(first, importer.LastSubmitReport);

        importer.ResetSubmit();
        Assert.Null(importer.LastSubmitReport);
    }

    [Fact]
    public async Task A_later_batch_that_fails_rolls_back_the_earlier_ones_and_a_retry_sends_everything()
    {
        var server = new Server { BeforeSave = FailOn(4) };
        var importer = NewImporter(server);
        var statusDuringRollback = SpreadsheetSubmitStatus.Idle;
        server.OnRollback = _ => { statusDuringRollback = importer.SubmitStatus; return Task.CompletedTask; };

        var report = await importer.SubmitAsync(Token);

        Assert.Equal([0, 1, 2, 3], Assert.Single(server.RollbackCalls));    // not the batch that failed
        Assert.Equal(SpreadsheetSubmitStatus.Running, statusDuringRollback);
        Assert.Empty(server.Stored);
        Assert.Equal(SpreadsheetSubmitStatus.Error, report.Status);
        Assert.Equal(SpreadsheetRollbackStatus.Done, report.Rollback);
        Assert.Equal([SpreadsheetBatchOutcome.RolledBack, SpreadsheetBatchOutcome.RolledBack, SpreadsheetBatchOutcome.Failed], report.Batches.Select(b => b.Outcome));
        Assert.Equal((6, 0), (report.SentCount, report.SavedCount));
        Assert.Equal((0, 0, 6), (importer.ImportedCount, importer.SubmitDone, importer.PendingCount));
        Assert.False(importer.MappingLocked);

        server.BeforeSave = null;
        Assert.Equal(6, (await importer.SubmitAsync(Token)).SavedCount);
        Assert.Equal(["row0", "row1", "row2", "row3", "row4", "row5"], server.Stored);
    }

    [Fact]
    public async Task The_first_batch_that_fails_has_nothing_to_roll_back()
    {
        var server = new Server { BeforeSave = FailOn(0) };

        Assert.Equal(SpreadsheetRollbackStatus.None, (await NewImporter(server).SubmitAsync(Token)).Rollback);
        Assert.Empty(server.RollbackCalls);
    }

    [Fact]
    public async Task A_rollback_leaves_the_rows_of_an_earlier_submit_alone()
    {
        var server = new Server
        {
            BeforeSave = (rows, _) => Task.FromResult<IReadOnlyList<SpreadsheetRejectedRow>?>([.. rows.Where(r => r.Index is 1 or 3 or 5).Select(r => new SpreadsheetRejectedRow(r.Index, "no"))]),
        };
        var importer = NewImporter(server);
        await importer.SubmitAsync(Token);
        Assert.Equal([0, 2, 4], importer.AcceptedRowIndexes.Order());

        server.BeforeSave = FailOn(5);
        var retry = await importer.RetryRejectedAsync(Token);

        Assert.Equal([1, 3], Assert.Single(server.RollbackCalls));
        Assert.Equal(SpreadsheetRollbackStatus.Done, retry.Rollback);
        Assert.Equal([0, 2, 4], importer.AcceptedRowIndexes.Order());
        Assert.Equal(["row0", "row2", "row4"], server.Stored);
    }

    [Fact]
    public async Task A_rollback_that_fails_keeps_the_rows_accepted_says_so_and_can_be_tried_again()
    {
        var log = new Capture();
        var server = new Server { BeforeSave = FailOn(4), OnRollback = _ => throw new InvalidOperationException("secret connection string") };
        var importer = NewImporter(server);
        importer.Logger = log;

        var report = await importer.SubmitAsync(Token);

        Assert.Equal((SpreadsheetSubmitStatus.Error, SpreadsheetRollbackStatus.Failed), (report.Status, report.Rollback));
        Assert.Equal(4, report.SavedCount);
        Assert.Equal([0, 1, 2, 3], importer.AcceptedRowIndexes.Order());
        Assert.Equal([4, 5], importer.PendingRows.Select(r => r.Index));      // a resume never saves a row twice
        Assert.Null(importer.SubmitError);
        Assert.Contains(log.Entries, e => e.Level == LogLevel.Error && e.Text.Contains("rollback", StringComparison.Ordinal) && e.Error?.Message == "secret connection string");

        Assert.Equal(SpreadsheetRollbackStatus.Failed, await importer.RollbackAsync(Token));
        Assert.Equal((SpreadsheetSubmitStatus.Error, 4), (importer.SubmitStatus, importer.ImportedCount));

        server.OnRollback = null;
        Assert.Equal(SpreadsheetRollbackStatus.Done, await importer.RollbackAsync(Token));
        Assert.Empty(server.Stored);
        Assert.Equal((SpreadsheetSubmitStatus.Idle, 0, 6), (importer.SubmitStatus, importer.ImportedCount, importer.PendingCount));
        Assert.Equal(0, importer.LastSubmitReport!.SavedCount);
        Assert.Equal(SpreadsheetRollbackStatus.Done, importer.LastSubmitReport.Rollback);
    }

    [Fact]
    public async Task A_cancelled_submit_is_rolled_back_with_a_token_that_a_second_cancel_does_not_touch()
    {
        var server = new Server();
        var importer = NewImporter(server);
        server.BeforeSave = (rows, token) =>
        {
            if (rows[0].Index != 2) return Task.FromResult<IReadOnlyList<SpreadsheetRejectedRow>?>(null);
            importer.CancelSubmit();
            return Task.FromCanceled<IReadOnlyList<SpreadsheetRejectedRow>?>(token);
        };
        server.OnRollback = token =>
        {
            Assert.False(token.IsCancellationRequested);
            importer.CancelSubmit();
            Assert.False(token.IsCancellationRequested);
            return Task.CompletedTask;
        };

        var report = await importer.SubmitAsync(Token);

        Assert.Equal((SpreadsheetSubmitStatus.Cancelled, SpreadsheetRollbackStatus.Done), (report.Status, report.Rollback));
        Assert.Equal([SpreadsheetBatchOutcome.RolledBack, SpreadsheetBatchOutcome.Cancelled], report.Batches.Select(b => b.Outcome));
        Assert.Equal(0, importer.ImportedCount);
    }

    [Fact]
    public async Task The_token_of_the_caller_cancels_the_rollback_and_the_rows_stay_accepted()
    {
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var server = new Server { BeforeSave = FailOn(2) };
        server.OnRollback = async token =>
        {
            await caller.CancelAsync();
            token.ThrowIfCancellationRequested();
        };
        var importer = NewImporter(server);

        var report = await importer.SubmitAsync(caller.Token);

        Assert.Equal((SpreadsheetSubmitStatus.Error, SpreadsheetRollbackStatus.Cancelled), (report.Status, report.Rollback));
        Assert.Equal([0, 1], importer.AcceptedRowIndexes.Order());
        Assert.Equal(["row0", "row1"], server.Stored);
    }

    [Fact]
    public async Task A_token_that_stopped_the_submit_does_not_stop_its_rollback()
    {
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var server = new Server();
        server.BeforeSave = async (rows, token) =>
        {
            if (rows[0].Index == 2) await caller.CancelAsync();
            token.ThrowIfCancellationRequested();
            return null;
        };
        server.OnRollback = token => Task.Delay(1, token);

        var report = await NewImporter(server).SubmitAsync(caller.Token);

        Assert.Equal((SpreadsheetSubmitStatus.Cancelled, SpreadsheetRollbackStatus.Done), (report.Status, report.Rollback));
        Assert.Empty(server.Stored);
    }

    [Fact]
    public async Task A_timeout_of_the_host_rolls_back_too_before_it_reaches_the_caller()
    {
        // What HttpClient throws when it times out: not the token of the submit, so it is not caught, but the report is there.
        var server = new Server { BeforeSave = FailOn(4, () => new TaskCanceledException("timeout")) };
        var importer = NewImporter(server);

        await Assert.ThrowsAsync<TaskCanceledException>(() => importer.SubmitAsync(Token));

        Assert.Empty(server.Stored);
        Assert.Equal((SpreadsheetSubmitStatus.Error, SpreadsheetRollbackStatus.Done), (importer.LastSubmitReport!.Status, importer.LastSubmitReport.Rollback));
    }

    [Fact]
    public async Task An_import_that_is_done_can_be_undone()
    {
        var server = new Server();
        var importer = NewImporter(server);
        await importer.SubmitAsync(Token);

        Assert.Equal(SpreadsheetRollbackStatus.Done, await importer.RollbackAsync(Token));

        Assert.Empty(server.Stored);
        Assert.True(importer.CanSubmit);
        Assert.Equal(SpreadsheetRollbackStatus.None, await importer.RollbackAsync(Token));      // nothing left to remove
    }

    [Theory]
    [InlineData(false, "done", "removed again", false)]
    [InlineData(true, "failed", "could not be removed", true)]
    public async Task The_wizard_says_what_became_of_the_rows_already_saved(bool rollbackFails, string state, string text, bool stillImported)
    {
        var server = new Server { BeforeSave = FailOn(4), OnRollback = _ => rollbackFails ? throw new InvalidOperationException("x") : Task.CompletedTask };
        var importer = NewImporter(server);
        importer.NextStep();
        importer.NextStep();
        var cut = Render<KlySpreadsheetImport>(p => p.Add(x => x.Importer, importer));

        await cut.InvokeAsync(() => importer.SubmitAsync(Token));

        var note = cut.Find("[data-slot=spreadsheet-submit-rollback]");
        Assert.Equal(state, note.GetAttribute("data-state"));
        Assert.Contains(text, note.TextContent, StringComparison.Ordinal);
        Assert.Contains(text, cut.Find("[aria-live=polite]").TextContent, StringComparison.Ordinal);
        Assert.Equal(stillImported, cut.Find("[data-slot=spreadsheet-submit-resume]").TextContent.Contains("already imported and will not be sent again", StringComparison.Ordinal));
    }
}
