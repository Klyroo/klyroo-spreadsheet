using System.IO.Compression;
using System.Text;
using Xunit;

namespace Klyroo.Spreadsheet.Tests;

public sealed class SecurityAdversarialTests
{
    private sealed class Row
    {
        public string Code { get; set; } = "";
        public string Note { get; set; } = "";
    }

    [Fact]
    public void Xxe_doctype_entity_declaration_in_xlsx_is_refused()
    {
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            AddEntry(zip, "xl/workbook.xml", """
                <?xml version="1.0" encoding="UTF-8"?>
                <!DOCTYPE foo [ <!ENTITY xxe SYSTEM "file:///etc/passwd"> ]>
                <workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"
                          xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
                  <sheets><sheet name="&xxe;" sheetId="1" r:id="rId1"/></sheets>
                </workbook>
                """);
            AddEntry(zip, "xl/_rels/workbook.xml.rels", """
                <?xml version="1.0" encoding="UTF-8"?>
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                  <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/>
                </Relationships>
                """);
            AddEntry(zip, "xl/worksheets/sheet1.xml", """
                <?xml version="1.0" encoding="UTF-8"?>
                <worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
                  <sheetData><row r="1"><c r="A1" t="inlineStr"><is><t>ok</t></is></c></row></sheetData>
                </worksheet>
                """);
        }

        ms.Position = 0;
        Assert.ThrowsAny<Exception>(() => SpreadsheetXlsxReader.Read(ms, "xxe.xlsx"));
    }

    [Fact]
    public void High_compression_ratio_zip_bomb_entry_is_refused_by_byte_budget()
    {
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            AddEntry(zip, "xl/workbook.xml", """
                <?xml version="1.0" encoding="UTF-8"?>
                <workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"
                          xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
                  <sheets><sheet name="Bomb" sheetId="1" r:id="rId1"/></sheets>
                </workbook>
                """);
            AddEntry(zip, "xl/_rels/workbook.xml.rels", """
                <?xml version="1.0" encoding="UTF-8"?>
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                  <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/>
                </Relationships>
                """);
            // Highly compressible 256 KB XML payload (compresses to ~400 bytes) must be rejected against a 4 KB part budget.
            var bomb = new string('A', 256 * 1024);
            AddEntry(zip, "xl/worksheets/sheet1.xml", $$"""
                <?xml version="1.0" encoding="UTF-8"?>
                <worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
                  <sheetData><row r="1"><c r="A1" t="inlineStr"><is><t>{{bomb}}</t></is></c></row></sheetData>
                </worksheet>
                """);
        }

        Assert.True(ms.Length < 4096, "Compressed archive itself should be tiny.");
        ms.Position = 0;
        var error = Assert.Throws<InvalidDataException>(() => SpreadsheetXlsxReader.Read(ms, "bomb.xlsx", maxPartLength: 4096));
        Assert.Contains("too large", error.Message);
    }

    [Fact]
    public void Truncated_or_corrupted_zip_stream_throws_InvalidDataException()
    {
        using var truncated = new MemoryStream("PK\x03\x04truncated"u8.ToArray());
        Assert.Throws<InvalidDataException>(() => SpreadsheetXlsxReader.Read(truncated, "truncated.xlsx"));
    }

    [Theory]
    [InlineData("=CMD|' /C calc'!A0")]
    [InlineData("+1+1")]
    [InlineData("-1+1")]
    [InlineData("@SUM(A1:A10)")]
    [InlineData("\t=HYPERLINK(\"https://evil.test\")")]
    public void Csv_export_neutralizes_spreadsheet_formula_injection_payloads(string formula)
    {
        var schema = SpreadsheetSchema.For<Row>(s =>
        {
            s.Key = "sec-csv";
            s.Column(r => r.Code, c => c.Label("Code").Required());
            s.Column(r => r.Note, c => c.Label("Note").Rule("short", "Too long", v => v.Length <= 3));
        });

        var importer = new SpreadsheetImporter<Row>(schema);
        importer.LoadText($"Code,Note\nOK,\"{formula.Replace("\"", "\"\"")}\"\n", "hostile.csv");

        var csv = importer.ExportInvalidRowsCsv();
        Assert.Contains("'" + formula.TrimStart().Replace("\"", "\"\""), csv);
    }

    private static void AddEntry(ZipArchive zip, string path, string content)
    {
        var entry = zip.CreateEntry(path, CompressionLevel.SmallestSize);
        using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
        writer.Write(content);
    }
}
