using Xunit;

namespace Klyroo.Spreadsheet.Tests;

// Delimited text detects its separator from the first row outside quotes: the most frequent of tab, semicolon and comma wins,
// defaulting to comma when none appears, with tie-breaking precedence tab > semicolon > comma.
public sealed class SeparatorDetectionTests
{
    private static SpreadsheetImporter<ImportRow> NewImporter() => new(SpreadsheetSchema.For<ImportRow>(s =>
    {
        s.Column(r => r.Name);
    }));

    [Fact]
    public void Tab_wins_a_tie_with_semicolon()
    {
        var importer = NewImporter();

        importer.LoadText("A\tB;C");

        Assert.Equal(["A", "B;C"], importer.Headers);
    }

    [Fact]
    public void Semicolon_wins_a_tie_with_comma()
    {
        var importer = NewImporter();

        importer.LoadText("A;B,C");

        Assert.Equal(["A", "B,C"], importer.Headers);
    }

    [Fact]
    public void A_separator_inside_quotes_is_ignored()
    {
        var importer = NewImporter();

        importer.LoadText("\"A;B\",C");

        Assert.Equal(["A;B", "C"], importer.Headers);
    }

    [Fact]
    public void A_header_with_no_separator_produces_one_column()
    {
        var importer = NewImporter();

        importer.LoadText("Name");

        Assert.Equal(["Name"], importer.Headers);
    }

    [Fact]
    public void The_most_frequent_separator_wins_over_tie_precedence()
    {
        var importer = NewImporter();

        importer.LoadText("A,B,C;D");

        Assert.Equal(["A", "B", "C;D"], importer.Headers);
    }
}
