using System.Diagnostics;
using System.Globalization;
using System.Text;
using Klyroo.Spreadsheet;
using Xunit;

namespace Klyroo.Spreadsheet.Tests;

public sealed class PerformanceAndStressTests
{
    [Fact]
    public void SpreadsheetImporter_parses_normalizes_and_validates_5000_rows_fast()
    {
        var importer = Importer();
        var sw = Stopwatch.StartNew();
        importer.LoadText(Csv(5_000), "bulk.csv");
        sw.Stop();

        Assert.True(importer.FileLoaded);
        Assert.Equal(5_000, importer.ImportableRows.Count);
        Assert.Empty(importer.InvalidRows);
        // A loose bound for a hung import; the growth test below is the one that catches a quadratic step.
        Assert.True(sw.Elapsed < TimeBudget.Of(TimeSpan.FromSeconds(30)), $"5k spreadsheet import took too long: {sw.Elapsed}");
    }

    [Fact]
    public void Reading_four_times_the_rows_takes_about_four_times_as_long()
    {
        var growth = TimeBudget.Growth(n =>
        {
            var csv = Csv(n);
            return () => Importer().LoadText(csv, "bulk.csv");
        }, 5_000);

        Assert.True(growth < TimeBudget.MaxLinearGrowth, $"20,000 rows took {growth:F1} times as long as 5,000 rows");
    }

    private static SpreadsheetImporter<ImportRow> Importer() => new(SpreadsheetSchema.For<ImportRow>(sb =>
    {
        sb.Key = "bulk-orders";
        sb.Duplicates = SpreadsheetDuplicatesPolicy.Error;
        var colCode = sb.Column(r => r.Code, col => col.Label("Code").Required());
        sb.Column(r => r.Email, col => col.Label("Email").Required().Rule(SpreadsheetRule.Email()));
        sb.Column(r => r.Amount, col => col.Label("Amount").DecimalSeparator(',').Required().Rule(SpreadsheetRule.Min(0d)));
        sb.RowKey(colCode);
    }));

    private static string Csv(int rows)
    {
        var sb = new StringBuilder(rows * 48);
        sb.AppendLine("Code;Émail;Amount");
        for (var i = 1; i <= rows; i++)
        {
            var amount = (i * 1.25).ToString("F2", CultureInfo.InvariantCulture).Replace('.', ',');
            sb.Append($"SKU-{i:D6};user{i}@klyroo.dev;{amount}\n");
        }
        return sb.ToString();
    }
}
