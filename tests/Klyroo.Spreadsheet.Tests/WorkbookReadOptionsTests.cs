using System.Globalization;
using System.IO.Compression;
using System.Text;
using Xunit;

namespace Klyroo.Spreadsheet.Tests;

// What Excel stores besides plain values: formulas nobody calculated, error cells, strict workbooks, hidden sheets and rows, merged cells,
// and relationships written in every legal way. Each test builds the small workbook it reads.
[PinCulture]
public sealed class WorkbookReadOptionsTests
{
    private const string Transitional = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Strict = "http://purl.oclc.org/ooxml/officeDocument/relationships";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static MemoryStream Book(string sheetData, string after = "") => Book([("Sheet1", "", sheetData, after)]);

    private static MemoryStream Book(params (string Name, string Attributes, string SheetData, string After)[] sheets)
    {
        var parts = new List<(string, string)>
        {
            ("xl/workbook.xml", $"""<workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="{Transitional}"><sheets>{string.Concat(sheets.Select((s, i) => $"""<sheet name="{s.Name}" sheetId="{i + 1}" {s.Attributes} r:id="rId{i + 1}"/>"""))}</sheets></workbook>"""),
            ("xl/_rels/workbook.xml.rels", Rels(Transitional, [.. sheets.Select((_, i) => ("worksheet", $"worksheets/sheet{i + 1}.xml"))])),
        };
        parts.AddRange(sheets.Select((s, i) => ($"xl/worksheets/sheet{i + 1}.xml", Sheet(s.SheetData, s.After))));
        return XlsxHostileFileTests.Xlsx([.. parts]);
    }

    private static string Rels(string types, params (string Type, string Target)[] targets) =>
        $"""<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">{string.Concat(targets.Select((t, i) => $"""<Relationship Id="rId{i + 1}" Type="{types}/{t.Type}" Target="{t.Target}"/>"""))}</Relationships>""";

    private static string Sheet(string sheetData, string after = "") =>
        $"""<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData>{sheetData}</sheetData>{after}</worksheet>""";

    private static string Text(string cell, string text) => $"""<c r="{cell}" t="inlineStr"><is><t>{text}</t></is></c>""";

    private static string Merges(params string[] ranges) => $"<mergeCells>{string.Concat(ranges.Select(r => $"""<mergeCell ref="{r}"/>"""))}</mergeCells>";

    private static string[][] Rows(SpreadsheetSheet sheet) => [.. sheet.Rows.Select(r => r.ToArray())];

    private static async Task<SpreadsheetImporter<ImportRow>> ImportAsync(Stream file, SpreadsheetWorkbookReadOptions options)
    {
        var importer = new SpreadsheetImporter<ImportRow>(SpreadsheetSchema.For<ImportRow>(s =>
        {
            s.WorkbookReadOptions = options;
            s.Column(r => r.Name);
            s.Column(r => r.Amount);
        }));
        await importer.LoadFileAsync(file, "book.xlsx", cancellationToken: Token);
        return importer;
    }

    // Row 2: no <v> (a writer that never calculates), row 3: an empty <v> (openpyxl), row 4: a formula whose text result is empty (Excel).
    private const string Formulas = """
        <row r="1"><c r="A1" t="inlineStr"><is><t>Name</t></is></c><c r="B1" t="inlineStr"><is><t>Amount</t></is></c></row>
        <row r="2"><c r="A2" t="inlineStr"><is><t>a</t></is></c><c r="B2"><f>1+1</f></c></row>
        <row r="3"><c r="A3" t="inlineStr"><is><t>b</t></is></c><c r="B3"><f>1+2</f><v></v></c></row>
        <row r="4"><c r="A4" t="inlineStr"><is><t>c</t></is></c><c r="B4" t="str"><f>IF(TRUE,"")</f><v></v></c></row>
        <row r="5"><c r="A5" t="inlineStr"><is><t>d</t></is></c><c r="B5"><f>2+2</f><v>4</v></c></row>
        """;

    [Theory]
    [InlineData(SpreadsheetUncachedFormulaPolicy.Warn, SpreadsheetIssueLevel.Warning, 4)]
    [InlineData(SpreadsheetUncachedFormulaPolicy.Error, SpreadsheetIssueLevel.Error, 2)]
    public async Task A_formula_without_a_saved_value_raises_an_issue_on_its_cell(SpreadsheetUncachedFormulaPolicy policy, SpreadsheetIssueLevel level, int importable)
    {
        var importer = await ImportAsync(Book(Formulas), new() { UncachedFormulaPolicy = policy });

        var issues = importer.AllRows.SelectMany(r => r.Issues.Select(i => (r.RowNumber, i.Field, i.Code, i.Level))).ToArray();
        Assert.Equal([(2, "Amount", "cell.formula-uncached", level), (3, "Amount", "cell.formula-uncached", level)], issues);
        Assert.Equal(importable, importer.ImportableCount);
        Assert.Equal(4, importer.Value(3).Amount);
    }

    [Fact]
    public async Task A_formula_without_a_saved_value_is_an_empty_cell_by_default_and_the_issue_goes_when_the_cell_is_edited()
    {
        var ignored = await ImportAsync(Book(Formulas), SpreadsheetWorkbookReadOptions.Default);
        Assert.Equal(4, ignored.ImportableCount);
        Assert.All(ignored.AllRows, r => Assert.Empty(r.Issues));
        Assert.Null(ignored.Value(0).Amount);

        var refused = await ImportAsync(Book(Formulas), new() { UncachedFormulaPolicy = SpreadsheetUncachedFormulaPolicy.Error });
        refused.EditCell(0, "Amount", "2");
        Assert.Empty(refused.AllRows[0].Issues);
        Assert.Equal(2, refused.Value(0).Amount);
    }

    // An error saved by Excel, one that a formula returns as text, one that a writer left without a value, and the same characters typed as text.
    private const string Errors = """
        <row r="1"><c r="A1" t="inlineStr"><is><t>Name</t></is></c><c r="B1" t="inlineStr"><is><t>Amount</t></is></c></row>
        <row r="2"><c r="A2" t="e"><f>NA()</f><v>#N/A</v></c><c r="B2"><v>1</v></c></row>
        <row r="3"><c r="A3" t="str"><f>X()</f><v>#NAME?</v></c><c r="B3"><v>2</v></c></row>
        <row r="4"><c r="A4" t="inlineStr"><is><t>#N/A</t></is></c><c r="B4"><v>3</v></c></row>
        <row r="5"><c r="A5" t="e"><f>1/0</f></c><c r="B5"><v>4</v></c></row>
        """;

    [Fact]
    public async Task An_error_cell_blocks_its_row_even_in_a_text_column()
    {
        var importer = await ImportAsync(Book(Errors), new() { ExcelErrorPolicy = SpreadsheetExcelErrorPolicy.TreatAsIssue });

        Assert.Equal([2, 3], importer.InvalidRows.Select(r => r.RowNumber));
        var issue = Assert.Single(importer.InvalidRows[0].Issues);
        Assert.Equal(("Name", "cell.excel-error", SpreadsheetIssueLevel.Error), (issue.Field, issue.Code, issue.Level));
        Assert.Equal("#N/A", Assert.Single(issue.Args!));
        Assert.Equal("#N/A", importer.Value(2).Name);    // typed as text: not an error of Excel
        Assert.Null(importer.Value(3).Name);             // no value was saved: an uncached formula, not an error with an empty name
    }

    [Theory]
    [InlineData(SpreadsheetExcelErrorPolicy.KeepRaw, "#N/A", "#NAME?")]
    [InlineData(SpreadsheetExcelErrorPolicy.TreatAsEmpty, "", "")]
    public void An_error_cell_is_its_text_or_empty_without_an_issue(SpreadsheetExcelErrorPolicy policy, string first, string second)
    {
        var sheet = SpreadsheetXlsxReader.Read(Book(Errors), "e.xlsx", new SpreadsheetWorkbookReadOptions { ExcelErrorPolicy = policy }).Sheets[0];

        Assert.Equal([first, second, "#N/A", ""], sheet.Rows.Skip(1).Select(r => r[0]));
        Assert.True(sheet.CellDiagnostics is null or { Count: 0 });
    }

    [Fact]
    public void A_strict_workbook_is_read_with_its_iso_dates()
    {
        // ISO/IEC 29500 Strict: other namespaces, other relationship types, and dates as text (Excel saves this as "Strict Open XML").
        var cells = string.Concat(new[] { "2026-03-04", "2026-03-04T10:30:00", "2026-03-04T10:30:15.000", "2026-03-04T10:29:59.9999", "2026-03-04T00:00:00Z", "10:30:00", "2026-03-04T10:30:00+02:00", "2026-02-30", "03/04/2026" }
            .Select((d, i) => $"""<row r="{i + 1}"><c r="A{i + 1}" t="d"><v>{d}</v></c></row>"""));
        using var file = XlsxHostileFileTests.Xlsx(
            ("_rels/.rels", Rels(Strict, ("officeDocument", "xl/workbook.xml"))),
            ("xl/workbook.xml", $"""<workbook xmlns="http://purl.oclc.org/ooxml/spreadsheetml/main" xmlns:r="{Strict}" conformance="strict"><sheets><sheet name="Dates" sheetId="1" r:id="rId1"/></sheets></workbook>"""),
            ("xl/_rels/workbook.xml.rels", Rels(Strict, ("worksheet", "worksheets/sheet1.xml"))),
            ("xl/worksheets/sheet1.xml", $"""<worksheet xmlns="http://purl.oclc.org/ooxml/spreadsheetml/main"><sheetData>{cells}</sheetData></worksheet>"""));

        var sheet = Assert.Single(SpreadsheetXlsxReader.Read(file, "strict.xlsx").Sheets);

        // An offset, a day that does not exist and a date that is not ISO are left for the parser of the column, not guessed.
        Assert.Equal(
            ["2026-03-04", "2026-03-04 10:30", "2026-03-04 10:30:15", "2026-03-04 10:30", "2026-03-04", "10:30", "2026-03-04T10:30:00+02:00", "2026-02-30", "03/04/2026"],
            sheet.Rows.Select(r => r[0]));
    }

    [Theory]
    [InlineData("worksheets/my sheet.xml")]
    [InlineData("/xl/worksheets/my sheet.xml")]
    [InlineData("./worksheets/my%20sheet.xml")]
    [InlineData("..\\xl\\worksheets\\my sheet.xml")]
    [InlineData("../xl/drawings/../worksheets/my sheet.xml")]
    [InlineData("Worksheets/My Sheet.xml")]
    public void A_relationship_target_is_resolved_inside_the_archive(string target)
    {
        using var file = XlsxHostileFileTests.Xlsx(
            ("xl/workbook.xml", $"""<workbook xmlns:r="{Transitional}"><sheets><sheet name="S" sheetId="1" r:id="rId1"/></sheets></workbook>"""),
            ("xl/_rels/workbook.xml.rels", Rels(Transitional, ("worksheet", target))),
            ("xl/worksheets/my sheet.xml", Sheet($"<row>{Text("A1", "found")}</row>")));

        Assert.Equal("found", SpreadsheetXlsxReader.Read(file, "t.xlsx").Sheets[0].Rows[0][0]);
    }

    [Theory]
    [InlineData("../../secret.xml", "worksheet", "")]
    [InlineData("%2e%2e/%2e%2e/secret.xml", "worksheet", "")]
    [InlineData("worksheets/sheet1.xml", "worksheet", " TargetMode=\"External\"")]
    [InlineData("worksheets/sheet1.xml", "chartsheet", "")]
    public void A_target_that_leaves_the_archive_or_is_not_a_worksheet_is_not_read(string target, string type, string attributes)
    {
        using var file = XlsxHostileFileTests.Xlsx(
            ("xl/workbook.xml", $"""<workbook xmlns:r="{Transitional}"><sheets><sheet name="S" sheetId="1" r:id="rId1"/></sheets></workbook>"""),
            ("xl/_rels/workbook.xml.rels", Rels(Transitional, (type, target)).Replace("/></Relationships>", $"{attributes}/></Relationships>", StringComparison.Ordinal)),
            ("secret.xml", Sheet($"<row>{Text("A1", "secret")}</row>")),
            ("xl/worksheets/sheet1.xml", Sheet($"<row>{Text("A1", "x")}</row>")));

        Assert.Throws<InvalidDataException>(() => SpreadsheetXlsxReader.Read(file, "t.xlsx"));
    }

    [Fact]
    public void The_workbook_and_its_shared_strings_are_found_by_relationship_where_ever_they_are()
    {
        using var file = XlsxHostileFileTests.Xlsx(
            ("_rels/.rels", Rels(Transitional, ("officeDocument", "/book/main.xml"))),
            ("book/main.xml", $"""<workbook xmlns:r="{Transitional}"><sheets><sheet name="S" sheetId="1" r:id="rId1"/></sheets></workbook>"""),
            ("book/_rels/main.xml.rels", Rels(Transitional, ("worksheet", "one.xml"), ("sharedStrings", "../texts.xml"))),
            ("texts.xml", "<sst><si><t>shared</t></si></sst>"),
            ("book/one.xml", Sheet("""<row><c t="s"><v>0</v></c></row>""")));

        Assert.Equal("shared", SpreadsheetXlsxReader.Read(file, "moved.xlsx").Sheets[0].Rows[0][0]);
    }

    [Fact]
    public void Hidden_sheets_are_marked_and_left_out_on_demand()
    {
        MemoryStream File() => Book(
            ("Shown", "", $"<row>{Text("A1", "1")}</row>", ""),
            ("Hidden", "state=\"hidden\"", $"<row>{Text("A1", "2")}</row>", ""),
            ("Very", "state=\"veryHidden\"", $"<row>{Text("A1", "3")}</row>", ""));

        Assert.Equal([("Shown", false), ("Hidden", true), ("Very", true)], SpreadsheetXlsxReader.Read(File(), "h.xlsx").Sheets.Select(s => (s.Name, s.IsHidden)));
        Assert.Equal(["Shown"], SpreadsheetXlsxReader.Read(File(), "h.xlsx", new SpreadsheetWorkbookReadOptions { SkipHiddenSheets = true }).Sheets.Select(s => s.Name));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Hidden_rows_are_left_out_on_demand_and_the_others_keep_their_numbers(bool expandMergedCells)
    {
        MemoryStream File() => Book($"""<row r="1">{Text("A1", "head")}</row><row r="2" hidden="1">{Text("A2", "x")}</row><row hidden="true">{Text("A3", "y")}</row><row>{Text("A4", "z")}</row>""");

        Assert.Equal(4, SpreadsheetXlsxReader.Read(File(), "h.xlsx").Sheets[0].Rows.Count);
        var sheet = SpreadsheetXlsxReader.Read(File(), "h.xlsx", new SpreadsheetWorkbookReadOptions { SkipHiddenRows = true, ExpandMergedCells = expandMergedCells }).Sheets[0];
        Assert.Equal([["head"], ["z"]], Rows(sheet));
        Assert.Equal([1, 4], sheet.RowNumbers);
    }

    [Fact]
    public void A_merged_range_gives_its_value_to_every_cell_only_on_demand()
    {
        MemoryStream File() => Book(
            $"""<row r="1">{Text("A1", "Region")}{Text("B1", "City")}</row><row r="2">{Text("A2", "North")}{Text("B2", "Lille")}</row><row r="3">{Text("B3", "Arras")}</row><row r="4" hidden="1">{Text("B4", "Douai")}</row>""",
            Merges("A2:A5", "C1:D1", "$B$6:$C$6"));

        Assert.Equal([["Region", "City"], ["North", "Lille"], ["", "Arras"], ["", "Douai"]], Rows(SpreadsheetXlsxReader.Read(File(), "m.xlsx").Sheets[0]));

        var sheet = SpreadsheetXlsxReader.Read(File(), "m.xlsx", new SpreadsheetWorkbookReadOptions { ExpandMergedCells = true, SkipHiddenRows = true }).Sheets[0];
        Assert.Equal([["Region", "City"], ["North", "Lille"], ["North", "Arras"], ["North"]], Rows(sheet));
        Assert.Equal([1, 2, 3, 5], sheet.RowNumbers);
    }

    [Fact]
    public async Task A_merged_error_blocks_every_row_of_its_range()
    {
        var importer = await ImportAsync(
            Book($"""<row r="1">{Text("A1", "Name")}{Text("B1", "Amount")}</row><row r="2"><c r="A2" t="e"><v>#REF!</v></c><c r="B2"><v>1</v></c></row><row r="3"><c r="B3"><v>2</v></c></row>""", Merges("A2:A3")),
            new() { ExpandMergedCells = true, ExcelErrorPolicy = SpreadsheetExcelErrorPolicy.TreatAsIssue });

        Assert.Equal([2, 3], importer.InvalidRows.Select(r => r.RowNumber));
    }

    [Theory]
    [InlineData("""<c r="A1"><v>1</v></c>""")]
    [InlineData("""<c r="A1"><f>1+1</f></c>""")]   // no value to copy, only a finding
    public void Overlapping_merged_ranges_cannot_multiply_the_work(string cell)
    {
        // Each range is under the limit and fills nothing new after the first one: without a shared count, 5,000 of them are 5 billion steps.
        using var file = Book($"<row r=\"1\">{cell}</row>", Merges([.. Enumerable.Repeat("A1:J100000", 5_000)]));
        var options = new SpreadsheetWorkbookReadOptions { ExpandMergedCells = true, UncachedFormulaPolicy = SpreadsheetUncachedFormulaPolicy.Warn };

        Assert.Contains("merged cells", Assert.Throws<InvalidDataException>(() => SpreadsheetXlsxReader.Read(file, "m.xlsx", options)).Message);
    }

    [Theory]
    [InlineData("""<row r="1"><c r="A1"><v>1</v></c></row>""", "A2147483646:A2147483647")]
    [InlineData("""<row r="1048577"><c r="A1048577"><v>1</v></c></row>""", "A1:A2")]
    [InlineData("""<row r="1048576"><c><v>1</v></c></row><row><c><v>1</v></c></row>""", "A1:A2")]
    public void A_row_past_the_last_one_of_Excel_is_refused(string sheetData, string merge)
    {
        using var file = Book(sheetData, Merges(merge));

        Assert.Contains("last row", Assert.Throws<InvalidDataException>(() => SpreadsheetXlsxReader.Read(file, "r.xlsx", new SpreadsheetWorkbookReadOptions { ExpandMergedCells = true })).Message);
    }

    [Fact]
    public void Thousands_of_sheets_that_are_not_in_the_archive_are_looked_up_without_scanning_it_for_each()
    {
        // 20,000 sheets and 20,000 entries: a scan of the entries per sheet would be 400 million comparisons.
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Add(string path, string content)
            {
                using var writer = new StreamWriter(zip.CreateEntry(path, CompressionLevel.Fastest).Open(), new UTF8Encoding(false));
                writer.Write(content);
            }
            Add("xl/workbook.xml", $"""<workbook xmlns:r="{Transitional}"><sheets>{string.Concat(Enumerable.Range(1, 20_000).Select(i => $"""<sheet name="S{i}" sheetId="{i}" r:id="rId{i}"/>"""))}</sheets></workbook>""");
            Add("xl/_rels/workbook.xml.rels", Rels(Transitional, [.. Enumerable.Range(1, 20_000).Select(i => ("worksheet", i == 1 ? "worksheets/SHEET1.xml" : $"worksheets/none{i}.xml"))]));
            for (var i = 0; i < 20_000; i++) Add($"xl/media/{i.ToString(CultureInfo.InvariantCulture)}.txt", "");
            Add("xl/worksheets/sheet1.xml", Sheet($"<row>{Text("A1", "x")}</row>"));
        }
        ms.Position = 0;

        var watch = System.Diagnostics.Stopwatch.StartNew();
        Assert.Single(SpreadsheetXlsxReader.Read(ms, "many.xlsx").Sheets);
        Assert.True(watch.Elapsed < TimeBudget.Of(TimeSpan.FromSeconds(5)), $"Looking up 20,000 parts took {watch.Elapsed}");
    }

    // The same choices on a legacy .xls workbook.
    private static readonly byte[] XlsCells = Biff.Cat(
        Biff.Label(0, 0, 0, "Region"), Biff.Label(0, 1, 0, "City"),
        Biff.Label(1, 0, 0, "North"), Biff.Label(1, 1, 0, "Lille"),
        Biff.Label(2, 1, 0, "Arras"),
        Biff.Label(3, 1, 0, "Douai"),
        Biff.BoolErr(4, 0, 0, 0x07, isError: true),
        Biff.Formula(5, 0, 0, Biff.FormulaString()));

    private static byte[] XlsRow(int row, bool hidden) => Biff.Rec(0x0208, new Bytes().U16(row).Zeros(10).U16(hidden ? 0x20 : 0).U16(0).ToArray());

    private static byte[] XlsMerge(int firstRow, int lastRow, int firstColumn, int lastColumn, int count = 1)
    {
        var bytes = new Bytes().U16(count);
        for (var i = 0; i < count; i++) bytes = bytes.U16(firstRow).U16(lastRow).U16(firstColumn).U16(lastColumn);
        return Biff.Rec(0x00E5, bytes.ToArray());
    }

    private static SpreadsheetWorkbook ReadXls(SpreadsheetWorkbookReadOptions options, params byte[][] more)
    {
        var book = new XlsBook { Sst = SstWriter.Build() };
        book.Sheets.Add(new XlsSheet("Shown", Biff.Cat([XlsCells, .. more])));
        book.Sheets.Add(new XlsSheet("Hidden", Biff.Label(0, 0, 0, "x"), State: 1));
        return SpreadsheetXlsReader.Read(new MemoryStream(book.BuildFile()), "book.xls", options);
    }

    [Fact]
    public void The_options_apply_to_a_legacy_workbook_too()
    {
        var workbook = ReadXls(new SpreadsheetWorkbookReadOptions
        {
            SkipHiddenSheets = true,
            SkipHiddenRows = true,
            ExpandMergedCells = true,
            ExcelErrorPolicy = SpreadsheetExcelErrorPolicy.TreatAsIssue,
            UncachedFormulaPolicy = SpreadsheetUncachedFormulaPolicy.Error,
        }, XlsRow(2, hidden: false), XlsRow(3, hidden: true), XlsMerge(1, 3, 0, 0));

        var sheet = Assert.Single(workbook.Sheets);
        Assert.Equal([["Region", "City"], ["North", "Lille"], ["North", "Arras"], ["#DIV/0!"], []], Rows(sheet));
        Assert.Equal([1, 2, 3, 5, 6], sheet.RowNumbers);
        Assert.Equal(
            [(5, 0, SpreadsheetCellDiagnosticKind.ExcelError), (6, 0, SpreadsheetCellDiagnosticKind.UncachedFormulaError)],
            sheet.CellDiagnostics!.Select(d => (d.RowNumber, d.ColumnIndex, d.Kind)));
    }

    [Fact]
    public void Overlapping_merged_ranges_of_a_legacy_workbook_cannot_multiply_the_work()
    {
        Assert.Contains("merged cells", Assert.Throws<InvalidDataException>(() =>
            ReadXls(new SpreadsheetWorkbookReadOptions { ExpandMergedCells = true }, XlsMerge(0, 65535, 0, 9, count: 1_000))).Message);
    }
}
