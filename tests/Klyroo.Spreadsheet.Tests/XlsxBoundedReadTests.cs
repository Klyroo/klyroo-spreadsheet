using System.IO.Compression;
using System.Text;
using Xunit;

namespace Klyroo.Spreadsheet.Tests;

public sealed class XlsxBoundedReadTests
{
    [Fact]
    public void Worksheet_exceeding_part_budget_is_refused()
    {
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            AddEntry(zip, "xl/workbook.xml", """
                <?xml version="1.0" encoding="UTF-8"?>
                <workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"
                          xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
                  <sheets><sheet name="Sheet1" sheetId="1" r:id="rId1"/></sheets>
                </workbook>
                """);
            AddEntry(zip, "xl/_rels/workbook.xml.rels", """
                <?xml version="1.0" encoding="UTF-8"?>
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                  <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/>
                </Relationships>
                """);
            var padding = new string(' ', 6000);
            AddEntry(zip, "xl/worksheets/sheet1.xml", $$"""
                <?xml version="1.0" encoding="UTF-8"?>
                <worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
                  <sheetData><row r="1"><c r="A1" t="inlineStr"><is><t>ok</t></is></c></row></sheetData>
                  <!-- {{padding}} -->
                </worksheet>
                """);
        }

        ms.Position = 0;
        var error = Assert.Throws<InvalidDataException>(() =>
            SpreadsheetXlsxReader.Read(ms, "large.xlsx", maxPartLength: 1024));
        Assert.Contains("too large", error.Message);
    }

    [Fact]
    public void BoundedReadStream_refuses_decompressed_bytes_beyond_budget()
    {
        using var payload = new MemoryStream(new byte[2048]);
        using var bounded = new SpreadsheetXlsxReader.BoundedReadStream(payload, maxBytes: 1024, "xl/worksheets/sheet1.xml");
        var buffer = new byte[512];

        Assert.Equal(512, bounded.Read(buffer, 0, buffer.Length));
        Assert.Equal(512, bounded.Read(buffer, 0, buffer.Length));
        var error = Assert.Throws<InvalidDataException>(() => bounded.Read(buffer, 0, buffer.Length));
        Assert.Contains("too large", error.Message);
    }

    private static void AddEntry(ZipArchive zip, string path, string content)
    {
        var entry = zip.CreateEntry(path, CompressionLevel.SmallestSize);
        using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
        writer.Write(content);
    }
}
