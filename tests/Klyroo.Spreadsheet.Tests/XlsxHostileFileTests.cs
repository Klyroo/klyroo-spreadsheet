using System.IO.Compression;
using System.Text;
using Xunit;

namespace Klyroo.Spreadsheet.Tests;

// Damaged or hostile .xlsx files must be refused with an InvalidDataException, the only exception the component and the
// native wizard turn into a message: any other one escapes the file input's event handler.
public sealed class XlsxHostileFileTests
{
    private const string Workbook = """
        <?xml version="1.0" encoding="UTF-8"?>
        <workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"
                  xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
          <sheets><sheet name="Sheet1" sheetId="1" r:id="rId1"/></sheets>
        </workbook>
        """;

    private const string Relationships = """
        <?xml version="1.0" encoding="UTF-8"?>
        <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
          <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/>
        </Relationships>
        """;

    private static string Sheet(string sheetData) => $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData>{sheetData}</sheetData></worksheet>
        """;

    [Fact]
    public void Malformed_xml_in_a_worksheet_is_an_InvalidDataException()
    {
        using var file = Xlsx(("xl/workbook.xml", Workbook), ("xl/_rels/workbook.xml.rels", Relationships), ("xl/worksheets/sheet1.xml", "<worksheet><sheetData><row r=\"1\"><c"));

        var error = Assert.Throws<InvalidDataException>(() => SpreadsheetXlsxReader.Read(file, "broken.xlsx"));
        Assert.Contains("not a valid .xlsx workbook", error.Message);
    }

    [Fact]
    public void A_document_type_declaration_is_an_InvalidDataException()
    {
        var workbook = Workbook.Replace("<workbook", "<!DOCTYPE foo [ <!ENTITY xxe SYSTEM \"file:///etc/passwd\"> ]>\n<workbook", StringComparison.Ordinal);
        using var file = Xlsx(("xl/workbook.xml", workbook), ("xl/_rels/workbook.xml.rels", Relationships), ("xl/worksheets/sheet1.xml", Sheet("")));

        Assert.Throws<InvalidDataException>(() => SpreadsheetXlsxReader.Read(file, "xxe.xlsx"));
    }

    [Fact]
    public void A_cell_reference_past_the_last_column_of_Excel_is_an_InvalidDataException()
    {
        // Twelve letters overflow an int: the column must not wrap to a negative index.
        using var file = Xlsx(("xl/workbook.xml", Workbook), ("xl/_rels/workbook.xml.rels", Relationships),
            ("xl/worksheets/sheet1.xml", Sheet("<row r=\"1\"><c r=\"ZZZZZZZZZZZZ1\" t=\"inlineStr\"><is><t>x</t></is></c></row>")));

        Assert.Throws<InvalidDataException>(() => SpreadsheetXlsxReader.Read(file, "far.xlsx"));
    }

    [Fact]
    public void The_last_column_of_Excel_is_read()
    {
        using var file = Xlsx(("xl/workbook.xml", Workbook), ("xl/_rels/workbook.xml.rels", Relationships),
            ("xl/worksheets/sheet1.xml", Sheet("<row r=\"1\"><c r=\"XFD1\" t=\"inlineStr\"><is><t>last</t></is></c></row>")));

        var row = Assert.Single(SpreadsheetXlsxReader.Read(file, "wide.xlsx").Sheets[0].Rows);
        Assert.Equal(16384, row.Count);
        Assert.Equal("last", row[^1]);
    }

    internal static MemoryStream Xlsx(params (string Path, string Content)[] parts)
    {
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, content) in parts)
            {
                var entry = zip.CreateEntry(path, CompressionLevel.SmallestSize);
                using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
                writer.Write(content);
            }
        }
        ms.Position = 0;
        return ms;
    }
}
