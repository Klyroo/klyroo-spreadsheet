using System.Text;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Klyroo.Spreadsheet.Tests;

// The separator and the encoding of delimited text can be set instead of detected, and the CSV downloads can use another separator
// than the comma: Excel in French, German, Spanish or Italian opens a comma-separated file as a single column.
[PinCulture]
public sealed class CsvDialectTests : BunitContext
{
    private const string Module = "./_content/Klyroo.Spreadsheet/klyroo-spreadsheet.js";

    public CsvDialectTests()
    {
        Services.AddKlyrooSpreadsheet();
    }

    private static SpreadsheetImporter<ImportRow> Importer(char? delimiter = null, Encoding? encoding = null) => new(SpreadsheetSchema.For<ImportRow>(sb =>
    {
        sb.Key = "people";
        sb.Delimiter = delimiter;
        sb.Encoding = encoding;
        sb.Column(r => r.Name, col => col.Label("Name").Required().Example("Ada; Lovelace"));
        sb.Column(r => r.Note, col => col.Label("Note").Example("=1+1"));
    }));

    // Export

    [Fact]
    public void The_template_can_use_another_separator()
    {
        Assert.Equal("\uFEFF\"Name\";\"Note\"\r\n\"Ada; Lovelace\";\"'=1+1\"\r\n".ReplaceLineEndings(), Importer().ExportTemplateCsv(';'));
        Assert.Equal(Importer().ExportTemplateCsv().Replace("\",\"", "\";\"", StringComparison.Ordinal), Importer().ExportTemplateCsv(';'));
    }

    [Fact]
    public void The_invalid_rows_can_use_another_separator()
    {
        var importer = Importer();
        importer.LoadText("Name;Note\n;x\nAda;y", "people.csv");

        var csv = importer.ExportInvalidRowsCsv('\t', i => i.Code, "Problems");

        Assert.Equal("\uFEFF\"Name\"\t\"Note\"\t\"Problems\"\r\n\"\"\t\"x\"\t\"Name: required\"\r\n".ReplaceLineEndings(), csv);
        Assert.Equal(importer.ExportInvalidRowsCsv(i => i.Code, "Problems").Replace("\",\"", "\"\t\"", StringComparison.Ordinal), csv);
    }

    [Theory]
    [InlineData('"')]
    [InlineData('\r')]
    [InlineData('\n')]
    public void A_quote_or_a_line_break_cannot_separate_cells(char delimiter)
    {
        Assert.Throws<ArgumentException>(() => Importer().ExportTemplateCsv(delimiter));
        Assert.Throws<ArgumentException>(() => Importer().ExportInvalidRowsCsv(delimiter));
        Assert.Throws<ArgumentException>(() => SpreadsheetImporter.ParseDelimitedSheet("a", delimiter));
        Assert.Throws<ArgumentException>(() => Importer(delimiter));
    }

    // Import

    [Fact]
    public void A_set_separator_is_used_instead_of_the_one_detected_on_the_first_row()
    {
        // Detection sees one comma and no semicolon on the first row.
        Assert.Equal(["Amount", "EUR"], SpreadsheetImporter.ParseDelimitedSheet("Amount, EUR\n12;5").Rows[0]);

        var sheet = SpreadsheetImporter.ParseDelimitedSheet("Amount, EUR\n12;5", ';');

        Assert.Equal(["Amount, EUR"], sheet.Rows[0]);
        Assert.Equal(["12", "5"], sheet.Rows[1]);
        Assert.Equal("Sheet 1", sheet.Name);
    }

    [Fact]
    public void The_schema_separator_applies_to_text_and_files()
    {
        var importer = Importer(delimiter: ';');
        importer.LoadText("Name, first;Note\nAda;x, y", "people.csv");

        Assert.Equal(["Name, first", "Note"], importer.Headers);
        Assert.Equal(';', importer.Schema.Delimiter);
        Assert.Null(Importer().Schema.Delimiter);
    }

    [Fact]
    public async Task The_schema_separator_applies_to_a_file_read_from_a_stream()
    {
        var importer = Importer(delimiter: '|');
        await importer.LoadFileAsync(new MemoryStream(Encoding.UTF8.GetBytes("Name|Note\nAda;Lovelace|x")), "people.txt", cancellationToken: Xunit.TestContext.Current.CancellationToken);

        Assert.Equal("Ada;Lovelace", importer.Value(0).Name);
    }

    [Fact]
    public void Pasted_text_is_still_detected_because_spreadsheets_copy_it_with_tabs()
    {
        var importer = Importer(delimiter: ';');
        importer.Paste("Name\tNote\nAda\tx");

        Assert.Equal(["Name", "Note"], importer.Headers);
        Assert.Equal("Ada", importer.Value(0).Name);
    }

    [Fact]
    public async Task The_schema_encoding_decodes_text_files_instead_of_detecting_it()
    {
        // 0x80 is the euro sign in Windows-1252, which detection picks for text that is not UTF-8; in Latin-1 it is a control character.
        var bytes = Encoding.Latin1.GetBytes("Name;Note\nAda;10 \u0080");

        var detected = Importer();
        await detected.LoadFileAsync(new MemoryStream(bytes), "prices.csv", cancellationToken: Xunit.TestContext.Current.CancellationToken);
        var set = Importer(encoding: Encoding.Latin1);
        await set.LoadFileAsync(new MemoryStream(bytes), "prices.csv", cancellationToken: Xunit.TestContext.Current.CancellationToken);

        Assert.Equal("10 \u20AC", detected.Value(0).Note);
        Assert.Equal("10 \u0080", set.Value(0).Note);
        Assert.Same(Encoding.Latin1, set.Schema.Encoding);
    }

    [Fact]
    public async Task A_UTF16_file_without_a_byte_order_mark_reads_with_the_schema_encoding()
    {
        var bytes = Encoding.Unicode.GetBytes("Name;Note\nZoë;x");     // no byte order mark: detection cannot tell
        var importer = Importer(encoding: Encoding.Unicode);

        await importer.LoadFileAsync(new MemoryStream(bytes), "people.csv", cancellationToken: Xunit.TestContext.Current.CancellationToken);

        Assert.Equal("Zoë", importer.Value(0).Name);
    }

    // The component

    [Fact]
    public void The_downloads_of_the_wizard_use_the_schema_separator()
    {
        var importer = Importer(delimiter: ';');
        var module = JSInterop.SetupModule(Module);
        module.SetupVoid("downloadText", _ => true);
        var cut = Render<KlySpreadsheetImport>(p => p.Add(x => x.Importer, importer));

        cut.Find("[data-slot=spreadsheet-download-template]").Click();

        var call = Assert.Single(module.Invocations["downloadText"]);
        Assert.Equal("people-template.csv", call.Arguments[0]);
        Assert.Equal(importer.ExportTemplateCsv(';'), call.Arguments[1]);
    }

    [Fact]
    public void A_tab_separated_download_is_named_and_typed_as_such()
    {
        var importer = Importer(delimiter: '\t');
        var module = JSInterop.SetupModule(Module);
        module.SetupVoid("downloadText", _ => true);
        var cut = Render<KlySpreadsheetImport>(p => p.Add(x => x.Importer, importer));

        cut.Find("[data-slot=spreadsheet-download-template]").Click();

        var call = Assert.Single(module.Invocations["downloadText"]);
        Assert.Equal("people-template.tsv", call.Arguments[0]);
        Assert.Equal(importer.ExportTemplateCsv('\t'), call.Arguments[1]);
        Assert.Equal("text/tab-separated-values;charset=utf-8", call.Arguments[2]);
    }
}
