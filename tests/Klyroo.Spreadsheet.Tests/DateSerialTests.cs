using Xunit;

namespace Klyroo.Spreadsheet.Tests;

// Excel's 1900 date system keeps the 29 February 1900 of Lotus 1-2-3: serial 60 is that day, which never existed, so every
// serial below it is one day later than an OLE Automation date of the same number.
public sealed class DateSerialTests
{
    [Theory]
    [InlineData(1, "1900-01-01")]
    [InlineData(31, "1900-01-31")]
    [InlineData(59, "1900-02-28")]
    [InlineData(59.5, "1900-02-28 12:00")]
    [InlineData(61, "1900-03-01")]
    [InlineData(45658, "2025-01-01")]
    public void Serials_of_the_1900_system_give_the_date_Excel_shows(double serial, string expected)
    {
        Assert.Equal(expected, SpreadsheetDateFormats.FormatSerial(serial, date1904: false));
    }

    [Fact]
    public void The_29_February_1900_of_Excel_is_not_turned_into_another_date()
    {
        Assert.Null(SpreadsheetDateFormats.FormatSerial(60, date1904: false));
        Assert.Null(SpreadsheetDateFormats.FormatSerial(60.25, date1904: false));
    }

    [Fact]
    public void The_1904_system_has_no_leap_day_to_correct()
    {
        Assert.Equal("1904-01-02", SpreadsheetDateFormats.FormatSerial(1, date1904: true));
        Assert.Equal("1904-03-01", SpreadsheetDateFormats.FormatSerial(60, date1904: true));
    }

    [Theory]
    [InlineData(2958465.999999)]
    [InlineData(2958466)]
    [InlineData(-1)]
    public void A_serial_out_of_the_range_of_dates_gives_no_date_and_does_not_throw(double serial)
    {
        Assert.Null(SpreadsheetDateFormats.FormatSerial(serial, date1904: false));
    }

    [Fact]
    public void The_xlsx_reader_reads_a_January_1900_date_as_Excel_shows_it()
    {
        using var file = XlsxHostileFileTests.Xlsx(
            ("xl/workbook.xml", """
                <workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
                  <sheets><sheet name="Sheet1" sheetId="1" r:id="rId1"/></sheets>
                </workbook>
                """),
            ("xl/_rels/workbook.xml.rels", """
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                  <Relationship Id="rId1" Target="worksheets/sheet1.xml" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet"/>
                </Relationships>
                """),
            ("xl/styles.xml", """
                <styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><cellXfs count="2"><xf numFmtId="0"/><xf numFmtId="14"/></cellXfs></styleSheet>
                """),
            ("xl/worksheets/sheet1.xml", """
                <worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData><row r="1"><c r="A1" s="1"><v>1</v></c><c r="B1" s="1"><v>45658</v></c></row></sheetData></worksheet>
                """));

        Assert.Equal(["1900-01-01", "2025-01-01"], SpreadsheetXlsxReader.Read(file, "dates.xlsx").Sheets[0].Rows[0]);
    }
}
