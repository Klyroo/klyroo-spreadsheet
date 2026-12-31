using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Klyroo.Spreadsheet.Tests;

public sealed class SpreadsheetTests : SpreadsheetComponentTests
{
    public SpreadsheetTests()
    {
        Services.AddKlyrooSpreadsheet();
    }

    [Fact]
    public void SpreadsheetImporter_normalizes_headers_detects_layout_and_suggests_columns_at_80_percent_pass_rate()
    {
        Assert.Equal("secure code", SpreadsheetImporter.NormalizeText("Secure Code * (required)"));
        Assert.Equal("prenom", SpreadsheetImporter.NormalizeText("Prénom"));
        Assert.Equal("Secure code", SpreadsheetImporter.HumanizeKey("secureCode"));

        var schema = SpreadsheetSchema.For<ImportRow>(s =>
        {
            s.Key = "rates";
            s.Column(r => r.Code, c => c.Label("Code").Required());
            s.Column(r => r.Price, c => c.Label("Unit Price").DecimalSeparator(',').Required().Rule(SpreadsheetRule.Min(0d)));
            s.Column(r => r.Currency, c => c.Label("Currency").Required().Options(
            [
                new SpreadsheetOption<string?>("EUR", "Euro", ["€", "EUR"]),
                new SpreadsheetOption<string?>("USD", "US Dollar", ["$", "USD"])
            ]));
        });

        var importer = new SpreadsheetImporter<ImportRow>(schema);

        // Title row on line 1, headers on line 2, "Amount" instead of "Unit Price" so price is missing and gets a suggestion!
        var csv = "Export Report 2026;;\nCode;Amount;Currency\nA1;12,50;€\nA2;45,00;USD";
        importer.LoadText(csv, "rates.csv");

        Assert.True(importer.FileLoaded);
        Assert.Equal(2, importer.HeaderRowNumber);
        Assert.Single(importer.MissingFields);
        Assert.Equal("Price", importer.MissingFields[0].Column.Key);

        // Suggestion must identify "Amount" (since 100% >= 80% of samples parse as valid numbers >= 0) without auto-applying
        var suggestion = importer.MissingFields[0].Suggestion;
        Assert.NotNull(suggestion);
        Assert.Equal("Amount", suggestion.HeaderText);

        // Apply suggestion
        importer.AssignColumn("Price", suggestion.HeaderIndex);
        Assert.Empty(importer.MissingFields);
        Assert.Equal(2, importer.ImportableRows.Count);
        Assert.Equal(12.5, importer.Value(0).Price);
        Assert.Equal("EUR", importer.Value(0).Currency);
    }

    [Fact]
    public void SpreadsheetImporter_handles_unknown_value_questions_duplicates_existing_records_and_inline_edits()
    {
        var schema = SpreadsheetSchema.For<ImportRow>(s =>
        {
            s.Key = "candidates";
            s.Duplicates = SpreadsheetDuplicatesPolicy.Error;
            s.ExistingRecords = new Dictionary<string, ImportRow>
            {
                ["bob@example.com"] = new ImportRow { Email = "bob@example.com", Level = "B2" }
            };
            s.ExistingAction = SpreadsheetExistingAction.Update;
            s.RowKey(s.Column(r => r.Email, c => c.Label("Email").Required().Rule(SpreadsheetRule.Email())));
            s.Column(r => r.Level, c => c.Label("Level").Required()
                .Options([new SpreadsheetOption<string?>("B1", "B1"), new SpreadsheetOption<string?>("B2", "B2")])
                .UnknownPolicy(SpreadsheetUnknownValuePolicy.Ask));
        });

        var importer = new SpreadsheetImporter<ImportRow>(schema);
        importer.Paste("Email\tLevel\nalice@example.com\tC1-Advanced\nalice@example.com\tB1\nbob@example.com\tB2");

        // 1 open question for "C1-Advanced", and duplicate key error on rows 0 and 1 ("alice@example.com")
        Assert.Single(importer.OpenQuestions);
        Assert.Equal("C1-Advanced", importer.OpenQuestions[0].RawValue);
        Assert.False(importer.CanSubmit);
        Assert.Equal(SpreadsheetRowMode.Update, importer.AllRows[2].Mode);

        // Answer question by mapping "C1-Advanced" -> "B2"
        importer.AnswerValue("Level", "C1-Advanced", new SpreadsheetValueAnswer(SpreadsheetValueAnswerAction.Map, "B2", "B2"));
        Assert.Empty(importer.OpenQuestions);

        // Fix duplicate email on row 1 via inline cell edit
        importer.EditCell(1, "Email", "charlie@example.com");
        Assert.True(importer.AllRows[1].Edited);
        Assert.Equal(3, importer.ImportableRows.Count);
        Assert.True(importer.CanSubmit);
    }

    [Fact]
    public async Task KlySpreadsheetImport_drives_wizard_steps_skips_resolved_steps_and_handles_batch_submit_rejections()
    {
        var badRowFailures = 0;
        var schema = SpreadsheetSchema.For<ImportRow>(s =>
        {
            s.Key = "users";
            s.BatchSize = 1;
            s.Column(r => r.Name, c => c.Label("Name").Required());
            s.OnSubmit = rows =>
            {
                if (rows[0].Value.Name == "BadRow" && badRowFailures++ == 0)
                {
                    return Task.FromResult<IReadOnlyList<SpreadsheetRejectedRow>?>([
                        new SpreadsheetRejectedRow(rows[0].Index, "Server rejected name", "Name")
                    ]);
                }
                return Task.FromResult<IReadOnlyList<SpreadsheetRejectedRow>?>([]);
            };
        });

        var importer = new SpreadsheetImporter<ImportRow>(schema);
        var cut = Render<KlySpreadsheetImport>(p => p.Add(x => x.Importer, importer));

        Assert.Equal("file", importer.CurrentStepKey);
        importer.LoadText("Name\nGoodRow\nBadRow", "users.csv");
        cut.Render();

        // Columns and Values steps have no blockers -> NextStep skips both and lands directly on "review"!
        cut.Find("[data-slot=spreadsheet-nav-continue]").Click();
        Assert.Equal("review", importer.CurrentStepKey);

        // Continue to "submit" step
        cut.Find("[data-slot=spreadsheet-nav-continue]").Click();
        Assert.Equal("submit", importer.CurrentStepKey);

        // Run submit: GoodRow succeeds, BadRow is rejected by server on attempt 1
        await cut.InvokeAsync(() => importer.SubmitAsync(Xunit.TestContext.Current.CancellationToken));
        cut.Render();
        Assert.Equal(SpreadsheetSubmitStatus.Done, importer.SubmitStatus);
        Assert.Equal(1, importer.ImportedCount);
        Assert.Equal(1, importer.RejectedCount);
        Assert.NotNull(cut.Find("[data-slot=spreadsheet-rejected-box]"));

        // Retry rejected rows -> attempt > 1 succeeds
        await cut.InvokeAsync(() => importer.RetryRejectedAsync(Xunit.TestContext.Current.CancellationToken));
        cut.Render();
        Assert.Equal(0, importer.RejectedCount);
        Assert.Equal(2, importer.ImportedCount);
    }
}
