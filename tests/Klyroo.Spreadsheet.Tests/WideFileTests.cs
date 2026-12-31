using System.Linq.Expressions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Klyroo.Spreadsheet.Tests;

// Delimited text has no column limit of its own: a header line of 160,000 columns is only 2.7 MB. Like Excel, the importer keeps
// the first 16,384 columns of each row and says that it left the others out, instead of offering hundreds of thousands of columns.
[PinCulture]
public sealed class WideFileTests : SpreadsheetComponentTests
{
    public WideFileTests()
    {
        Services.AddKlyrooSpreadsheet();
    }

    private static string Row(int columns, string prefix) => string.Join(';', Enumerable.Range(0, columns).Select(i => prefix + i));

    [Fact]
    public void The_limit_is_the_one_of_Excel()
    {
        Assert.Equal(16_384, SpreadsheetSheet.MaxColumns);
    }

    [Fact]
    public void A_row_wider_than_the_limit_keeps_its_first_columns_and_the_sheet_says_so()
    {
        var text = Row(20_000, "h") + "\n" + Row(17_000, "v") + "\n" + "a;\"b;c\";d";

        var sheet = SpreadsheetImporter.ParseDelimitedSheet(text);

        Assert.True(sheet.ColumnsLeftOut);
        Assert.Equal(3, sheet.Rows.Count);
        Assert.Equal(SpreadsheetSheet.MaxColumns, sheet.Rows[0].Count);
        Assert.Equal("h16383", sheet.Rows[0][^1]);
        Assert.Equal(SpreadsheetSheet.MaxColumns, sheet.Rows[1].Count);
        Assert.Equal("v0", sheet.Rows[1][0]);
        Assert.Equal(["a", "b;c", "d"], sheet.Rows[2]);           // the rows after a cut one are read as before
        Assert.Equal([1, 2, 3], sheet.RowNumbers);
    }

    [Fact]
    public void A_quoted_field_past_the_limit_does_not_end_the_row_early()
    {
        var text = Row(SpreadsheetSheet.MaxColumns, "h") + ";\"x\ny\";\"z\"\nnext;row";

        var sheet = SpreadsheetImporter.ParseDelimitedSheet(text);

        Assert.True(sheet.ColumnsLeftOut);
        Assert.Equal(2, sheet.Rows.Count);
        Assert.Equal(["next", "row"], sheet.Rows[1]);
    }

    [Fact]
    public void A_row_of_exactly_the_limit_loses_nothing()
    {
        var sheet = SpreadsheetImporter.ParseDelimitedSheet(Row(SpreadsheetSheet.MaxColumns, "h") + "\n" + Row(3, "v") + "\n");

        Assert.False(sheet.ColumnsLeftOut);
        Assert.Equal(SpreadsheetSheet.MaxColumns, sheet.Rows[0].Count);
        Assert.False(SpreadsheetImporter.ParseDelimitedSheet("a;b\n1;2").ColumnsLeftOut);
    }

    [Fact]
    public void The_wizard_says_that_columns_were_left_out()
    {
        var importer = new SpreadsheetImporter<ImportRow>(SpreadsheetSchema.For<ImportRow>(s => s.Column(r => r.Name, c => c.Label("h0"))));
        importer.LoadText(Row(SpreadsheetSheet.MaxColumns + 5, "h") + "\n" + Row(3, "v"), "wide.csv");
        var cut = Render<KlySpreadsheetImport>(p => p.Add(x => x.Importer, importer));

        var notice = cut.Find("[data-slot=spreadsheet-column-limit]");

        Assert.Equal("Only the first 16,384 columns of the file are read.", notice.TextContent.Trim());
        Assert.Equal("v0", importer.Value(0).Name);
    }

    [Fact]
    public void A_file_within_the_limit_shows_no_column_notice()
    {
        var importer = new SpreadsheetImporter<ImportRow>(SpreadsheetSchema.For<ImportRow>(s => s.Column(r => r.Name, c => c.Label("h0"))));
        importer.LoadText("h0;h1\nv0;v1", "narrow.csv");
        var cut = Render<KlySpreadsheetImport>(p => p.Add(x => x.Importer, importer));

        Assert.Empty(cut.FindAll("[data-slot=spreadsheet-column-limit]"));
    }

    [Fact]
    public void Every_locale_translates_the_column_notice()
    {
        foreach (var (code, texts) in SpreadsheetLocales.Tables)
        {
            var notice = texts.ColumnLimitNotice(SpreadsheetSheet.MaxColumns);
            Assert.True(notice.Contains("16", StringComparison.Ordinal) && notice.Contains("384", StringComparison.Ordinal), $"{code}: {notice}");
            if (code != "en") Assert.NotEqual(SpreadsheetLocales.En.ColumnLimitNotice(SpreadsheetSheet.MaxColumns), notice);
        }
        Assert.Equal("Seules les 16\u202f384 premières colonnes du fichier sont lues.", SpreadsheetLocales.Fr.ColumnLimitNotice(SpreadsheetSheet.MaxColumns));
    }

    private static readonly Expression<Func<ImportRow, string?>>[] TextProperties =
    [
        r => r.Sku, r => r.Key, r => r.Name, r => r.Level, r => r.Code, r => r.Email, r => r.Note, r => r.Other, r => r.A, r => r.B,
        r => r.C, r => r.T, r => r.Updated, r => r.Created, r => r.Initial, r => r.Tier, r => r.City, r => r.Product, r => r.Mail, r => r.Lvl,
    ];

    [Fact]
    public void Finding_the_header_row_normalizes_each_cell_once_whatever_the_number_of_columns_of_the_schema()
    {
        // 20 rows of 2,000 cells that match no column: every cell is compared with every column of the schema.
        var text = string.Join('\n', Enumerable.Range(0, SpreadsheetImporter.HeaderScanRows).Select(r => Row(2_000, $"Ünmatched {r} ")));

        long Allocated(int columns)
        {
            var schema = SpreadsheetSchema.For<ImportRow>(s =>
            {
                foreach (var property in TextProperties.Take(columns)) s.Column(property, c => c.Headers("Other spelling", "Third spelling"));
            });
            void Load() => new SpreadsheetImporter<ImportRow>(schema).LoadText(text, "wide.csv");
            Load();                                         // fills the caches of the schema
            var before = GC.GetAllocatedBytesForCurrentThread();
            Load();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        // Normalizing a cell allocates, so the memory counts how often it is done. A time would depend on how busy the machine is.
        var growth = Allocated(20) / (double)Allocated(5);

        Assert.True(growth < 1.5, $"A schema of 20 columns allocated {growth:F2} times as much as one of 5");
    }
}
