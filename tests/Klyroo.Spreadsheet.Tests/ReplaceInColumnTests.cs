using Xunit;

namespace Klyroo.Spreadsheet.Tests;

// ReplaceInColumn fixes a value in a whole column at once (n/a to empty, a misspelt city, an abbreviation), as edits the user can revert cell by cell.
public sealed class ReplaceInColumnTests
{
    private static CancellationToken Token => Xunit.TestContext.Current.CancellationToken;

    private static SpreadsheetImporter<ImportRow> People(string csv)
    {
        var importer = new SpreadsheetImporter<ImportRow>(SpreadsheetSchema.For<ImportRow>(sb =>
        {
            sb.OnSubmit = _ => Task.FromResult<IReadOnlyList<SpreadsheetRejectedRow>?>(null);
            sb.Column(r => r.Name, c => c.Required());
            sb.Column(r => r.City);
            sb.Column(r => r.Age);
            sb.Column(r => r.Level, c => c.Options([new SpreadsheetOption<string?>("pro", "Pro"), new SpreadsheetOption<string?>("free", "Free")]).UnknownPolicy(SpreadsheetUnknownValuePolicy.Ask));
        }));
        importer.LoadText(csv, "people.csv");
        return importer;
    }

    private static string Text(SpreadsheetImporter importer, int row, string key) => importer.AllRows[row].Cells[key].Text;

    [Fact]
    public void A_whole_cell_match_ignores_case_and_spaces_and_leaves_longer_cells_alone()
    {
        var importer = People("Name;City;Age;Level\nAda;Paris;n/a;pro\nBob;Lyon; N/A ;pro\nCleo;Nice;N/A yet;pro\nDan;Lille;40;pro");
        Assert.Equal(3, importer.InvalidRows.Count);
        var changed = 0;
        importer.Changed += () => changed++;

        var count = importer.ReplaceInColumn("Age", "N/A", "");

        Assert.Equal(2, count);
        Assert.Equal(1, changed);
        Assert.Equal(["", "", "N/A yet", "40"], importer.AllRows.Select(r => r.Cells["Age"].Text));
        Assert.True(importer.AllRows[0].Cells["Age"].Edited);
        Assert.False(importer.AllRows[2].Cells["Age"].Edited);
        Assert.Equal("n/a", importer.AllRows[0].Cells["Age"].OriginalText);
        Assert.Equal([2], importer.InvalidRows.Select(r => r.Index));
        Assert.Null(importer.Value(0).Age);

        importer.RevertCell(0, "Age");
        Assert.Equal("n/a", Text(importer, 0, "Age"));
        Assert.Equal([0, 2], importer.InvalidRows.Select(r => r.Index));
    }

    [Fact]
    public void An_empty_value_fills_the_empty_cells()
    {
        var importer = People("Name;City;Age;Level\n;Paris;1;pro\nBob;Lyon;2;pro\n  ;Nice;3;pro");
        Assert.Equal(2, importer.InvalidRows.Count);

        Assert.Equal(2, importer.ReplaceInColumn("Name", "", " Unknown "));

        Assert.Equal(["Unknown", "Bob", "Unknown"], importer.AllRows.Select(r => r.Cells["Name"].Text));
        Assert.Empty(importer.InvalidRows);
    }

    [Fact]
    public void A_part_match_replaces_every_occurrence_in_the_cell()
    {
        var importer = People("Name;City;Age;Level\nAda;st. Denis;1;pro\nBob;Saint-Malo;2;pro\nCleo;St. Ouen St.;3;pro");

        Assert.Equal(2, importer.ReplaceInColumn("City", "St.", "Saint", SpreadsheetReplaceMatch.Part));

        Assert.Equal(["Saint Denis", "Saint-Malo", "Saint Ouen Saint"], importer.AllRows.Select(r => r.Cells["City"].Text));
        Assert.False(importer.AllRows[1].Cells["City"].Edited);
        Assert.Equal("Saint Denis", importer.Value(0).City);
    }

    [Fact]
    public void Replacing_an_unknown_choice_by_an_option_answers_its_question()
    {
        var importer = People("Name;City;Age;Level\nAda;Paris;1;Gold\nBob;Lyon;2;gold\nCleo;Nice;3;free");
        Assert.Single(importer.Questions);

        Assert.Equal(2, importer.ReplaceInColumn("Level", "gold", "Pro"));

        Assert.Empty(importer.Questions);
        Assert.Equal(["Pro", "Pro", "Free"], importer.AllRows.Select(r => r.Cells["Level"].DisplayText));
        Assert.Equal("pro", importer.Value(1).Level);
    }

    [Fact]
    public void Nothing_to_change_raises_no_event()
    {
        var importer = People("Name;City;Age;Level\nAda;Paris;1;pro");
        var changed = 0;
        importer.Changed += () => changed++;

        Assert.Equal(0, importer.ReplaceInColumn("City", "Lyon", "Paris"));
        Assert.Equal(0, importer.ReplaceInColumn("City", "PARIS", "Paris"));      // the same text

        Assert.Equal(0, changed);
        Assert.False(importer.AllRows[0].Cells["City"].Edited);
    }

    [Fact]
    public void Rows_left_out_change_too_and_accepted_rows_do_not()
    {
        var importer = People("Name;City;Age;Level\nAda;paris;1;pro\nBob;paris;2;pro");
        importer.DiscardRows([1]);

        Assert.Equal(2, importer.ReplaceInColumn("City", "paris", "Paris"));
        Assert.Equal("Paris", Text(importer, 1, "City"));
        Assert.Equal(SpreadsheetDiscardReason.Manual, importer.AllRows[1].DiscardReason);
    }

    [Fact]
    public async Task Rows_the_server_accepted_are_final()
    {
        var importer = People("Name;City;Age;Level\nAda;paris;1;pro\nBob;paris;2;pro");
        await importer.SubmitAsync(Token);
        Assert.Equal([0, 1], importer.AcceptedRowIndexes.Order());
        var changed = 0;
        importer.Changed += () => changed++;

        Assert.Equal(0, importer.ReplaceInColumn("City", "paris", "Paris"));

        Assert.Equal(0, changed);
        Assert.Equal("paris", Text(importer, 0, "City"));
    }

    [Fact]
    public void Wrong_arguments_are_refused()
    {
        var importer = People("Name;City;Age;Level\nAda;Paris;1;pro");

        Assert.Throws<ArgumentException>("fieldKey", () => importer.ReplaceInColumn("Town", "Paris", "Lyon"));
        Assert.Throws<ArgumentException>("find", () => importer.ReplaceInColumn("City", "", "Lyon", SpreadsheetReplaceMatch.Part));
        Assert.Throws<ArgumentException>("match", () => importer.ReplaceInColumn("City", "Paris", "Lyon", (SpreadsheetReplaceMatch)7));
        Assert.Throws<ArgumentNullException>("fieldKey", () => importer.ReplaceInColumn(null!, "Paris", "Lyon"));
        Assert.Throws<ArgumentNullException>("find", () => importer.ReplaceInColumn("City", null!, "Lyon"));
        Assert.Throws<ArgumentNullException>("replacement", () => importer.ReplaceInColumn("City", "Paris", null!));
        Assert.Equal("Paris", Text(importer, 0, "City"));

        Assert.Throws<ArgumentException>("fieldKey", () => importer.CountReplaceInColumn("Town", "Paris", "Lyon"));
        Assert.Throws<ArgumentException>("find", () => importer.CountReplaceInColumn("City", "", "Lyon", SpreadsheetReplaceMatch.Part));
        Assert.Throws<ArgumentException>("match", () => importer.CountReplaceInColumn("City", "Paris", "Lyon", (SpreadsheetReplaceMatch)7));
        Assert.Throws<ArgumentNullException>("replacement", () => importer.CountReplaceInColumn("City", "Paris", null!));
    }

    [Fact]
    public void The_count_is_what_a_replacement_would_change_and_changes_nothing()
    {
        var importer = People("Name;City;Age;Level\nAda;st. Denis;n/a;pro\nBob;Saint-Malo; N/A ;pro\nCleo;St. Ouen St.;N/A yet;pro\nDan;;40;pro");
        var changed = 0;
        importer.Changed += () => changed++;

        Assert.Equal(2, importer.CountReplaceInColumn("Age", "N/A", ""));
        Assert.Equal(2, importer.CountReplaceInColumn("City", "St.", "Saint", SpreadsheetReplaceMatch.Part));
        Assert.Equal(1, importer.CountReplaceInColumn("City", "", "Paris"));                 // the empty cells
        Assert.Equal(0, importer.CountReplaceInColumn("City", "saint-malo", "Saint-Malo"));  // already the text

        Assert.Equal(0, changed);
        Assert.All(importer.AllRows, r => Assert.DoesNotContain(r.Cells.Values, c => c.Edited));
        Assert.Equal(2, importer.ReplaceInColumn("City", "St.", "Saint", SpreadsheetReplaceMatch.Part));
        Assert.Equal(0, importer.CountReplaceInColumn("City", "St.", "Saint", SpreadsheetReplaceMatch.Part));
    }

    [Fact]
    public async Task The_count_leaves_out_the_rows_the_server_accepted()
    {
        var importer = People("Name;City;Age;Level\nAda;paris;1;pro\n;paris;2;pro");
        await importer.SubmitAsync(Token);
        Assert.Equal([0], importer.AcceptedRowIndexes);

        Assert.Equal(1, importer.CountReplaceInColumn("City", "paris", "Paris"));
    }
}
