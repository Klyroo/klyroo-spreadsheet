using Xunit;

namespace Klyroo.Spreadsheet.Tests;

// Excel stores numbers as binary doubles and saves the shortest text of the value: a formula result such as 0.1 + 0.2 is saved as
// 0.30000000000000004, where Excel shows 0.3. SpreadsheetNumberPrecision.Excel reads the 15 significant digits Excel shows; the default keeps
// every digit (pinned by XlsReaderTests).
public sealed class NumberPrecisionTests
{
    private static CancellationToken Token => Xunit.TestContext.Current.CancellationToken;

    public sealed class Price
    {
        public string? Name { get; set; }
        public decimal? Amount { get; set; }
        public double? Ratio { get; set; }
        public long? Id { get; set; }
        public DateTime? When { get; set; }
    }

    private const string Workbook = """
        <workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
          <sheets><sheet name="Sheet1" sheetId="1" r:id="rId1"/></sheets>
        </workbook>
        """;

    private const string Relationships = """
        <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
          <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/>
        </Relationships>
        """;

    // Style 1 is a date (built-in format 14).
    private const string Styles = """
        <styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
          <cellXfs count="2"><xf numFmtId="0"/><xf numFmtId="14" applyNumberFormat="1"/></cellXfs>
        </styleSheet>
        """;

    private static MemoryStream Book(string rows) => XlsxHostileFileTests.Xlsx(
        ("xl/workbook.xml", Workbook),
        ("xl/_rels/workbook.xml.rels", Relationships),
        ("xl/styles.xml", Styles),
        ("xl/worksheets/sheet1.xml", $"""<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData>{rows}</sheetData></worksheet>"""));

    private static string Cells(params string[] values) =>
        "<row r=\"1\">" + string.Concat(values.Select((v, i) => $"<c r=\"{(char)('A' + i)}1\"{v}</c>")) + "</row>";

    private static MemoryStream Noisy() => Book(Cells(
        "><v>0.30000000000000004</v>",
        " t=\"n\"><v>14.399999999999999</v>",
        "><v>1234567890123456</v>",
        "><v>-2.6750000000000003</v>",
        "><v>1.0000000000000001E-7</v>",
        " s=\"1\"><v>45000.5</v>",
        " t=\"str\"><v>0.30000000000000004</v>",
        "><v>0.1</v>"));

    [Fact]
    public void The_xlsx_reader_keeps_every_digit_by_default()
    {
        var sheet = SpreadsheetXlsxReader.Read(Noisy(), "noisy.xlsx").Sheets[0];

        Assert.Equal(["0.30000000000000004", "14.399999999999999", "1234567890123456", "-2.6750000000000003", "1.0000000000000001E-7", "2023-03-15 12:00", "0.30000000000000004", "0.1"], sheet.Rows[0]);
    }

    [Fact]
    public void The_xlsx_reader_rounds_the_numbers_that_are_not_whole_to_15_digits_with_the_Excel_precision()
    {
        var sheet = SpreadsheetXlsxReader.Read(Noisy(), "noisy.xlsx", SpreadsheetNumberPrecision.Excel).Sheets[0];

        // Whole numbers, dates and formula text results are left alone.
        Assert.Equal(["0.3", "14.4", "1234567890123456", "-2.675", "1E-07", "2023-03-15 12:00", "0.30000000000000004", "0.1"], sheet.Rows[0]);
    }

    [Fact]
    public void The_xls_reader_rounds_the_same_way_with_the_Excel_precision()
    {
        var book = new XlsBook();
        book.Sheets.Add(new XlsSheet("Sheet1", Biff.Cat(
            Biff.Number(0, 0, 0, 0.1 + 0.2),
            Biff.Number(0, 1, 0, 14.399999999999999),
            Biff.Number(0, 2, 0, 1234567890123456d),
            Biff.Rk(0, 3, 0, Biff.RkDouble(0.5)),
            Biff.Number(0, 4, 0, double.NaN))));

        var exact = SpreadsheetXlsReader.Read(new MemoryStream(book.BuildFile()), "noisy.xls").Sheets[0];
        var excel = SpreadsheetXlsReader.Read(new MemoryStream(book.BuildFile()), "noisy.xls", SpreadsheetNumberPrecision.Excel).Sheets[0];

        Assert.Equal(["0.30000000000000004", "14.399999999999999", "1234567890123456", "0.5", "#NUM!"], exact.Rows[0]);
        Assert.Equal(["0.3", "14.4", "1234567890123456", "0.5", "#NUM!"], excel.Rows[0]);
    }

    private static SpreadsheetImporter<Price> Importer(SpreadsheetNumberPrecision? precision) =>
        new(SpreadsheetSchema.For<Price>(s =>
        {
            if (precision is { } p) s.NumberPrecision = p;
            s.Column(r => r.Name);
            s.Column(r => r.Amount, c => c.Rule("cents", "At most two decimals", v => v == decimal.Round(v!.Value, 2)));
            s.Column(r => r.Ratio);
            s.Column(r => r.Id);
            s.Column(r => r.When);
        }));

    private static MemoryStream Prices() => Book(
        "<row r=\"1\"><c r=\"A1\" t=\"inlineStr\"><is><t>Name</t></is></c><c r=\"B1\" t=\"inlineStr\"><is><t>Amount</t></is></c><c r=\"C1\" t=\"inlineStr\"><is><t>Ratio</t></is></c><c r=\"D1\" t=\"inlineStr\"><is><t>Id</t></is></c><c r=\"E1\" t=\"inlineStr\"><is><t>When</t></is></c></row>"
        + "<row r=\"2\"><c r=\"A2\" t=\"inlineStr\"><is><t>Tea</t></is></c><c r=\"B2\"><v>14.399999999999999</v></c><c r=\"C2\"><v>0.30000000000000004</v></c><c r=\"D2\"><v>1234567890123456</v></c><c r=\"E2\" s=\"1\"><v>45000</v></c></row>");

    [Fact]
    public async Task The_Excel_precision_of_the_schema_gives_a_decimal_column_the_value_Excel_shows()
    {
        var importer = Importer(SpreadsheetNumberPrecision.Excel);
        await importer.LoadFileAsync(Prices(), "prices.xlsx", cancellationToken: Token);

        var row = importer.ToTyped(Assert.Single(importer.AllRows));

        Assert.Empty(row.Issues);
        Assert.Equal(14.4m, row.Value.Amount);
        Assert.Equal(0.3, row.Value.Ratio);
        Assert.Equal(1234567890123456L, row.Value.Id);
        Assert.Equal(new DateTime(2023, 3, 15), row.Value.When);
        Assert.Equal("14.4", row.Cells["Amount"].DisplayText);
    }

    [Fact]
    public async Task By_default_the_import_keeps_the_binary_noise_and_a_two_decimal_rule_refuses_it()
    {
        Assert.Equal(SpreadsheetNumberPrecision.Exact, Importer(null).Schema.NumberPrecision);
        var importer = Importer(null);
        await importer.LoadFileAsync(Prices(), "prices.xlsx", cancellationToken: Token);

        var row = importer.ToTyped(Assert.Single(importer.AllRows));

        Assert.Equal(14.399999999999999m, row.Value.Amount);
        Assert.Contains(row.Issues, i => i.Field == "Amount");
    }

    [Fact]
    public void Delimited_text_is_read_as_written_whatever_the_precision()
    {
        var importer = Importer(SpreadsheetNumberPrecision.Excel);
        importer.LoadText("Name;Amount;Ratio\nTea;14.39;0.30000000000000004", "prices.csv");

        var row = importer.ToTyped(Assert.Single(importer.AllRows));

        Assert.Equal(0.30000000000000004, row.Value.Ratio);
        Assert.Equal("0.30000000000000004", row.Cells["Ratio"].Text);
    }

    [Fact]
    public void An_undefined_precision_is_refused_when_the_schema_is_built()
    {
        var error = Assert.Throws<ArgumentOutOfRangeException>(() => SpreadsheetSchema.For<Price>(s =>
        {
            s.NumberPrecision = (SpreadsheetNumberPrecision)7;
            s.Column(r => r.Name);
        }));
        Assert.Equal("NumberPrecision", error.ParamName);
    }
}
