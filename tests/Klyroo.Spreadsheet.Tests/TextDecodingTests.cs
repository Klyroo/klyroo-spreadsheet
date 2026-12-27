using System.Text;
using Xunit;

namespace Klyroo.Spreadsheet.Tests;

// The encodings text exports actually come in: UTF-8 (with or without a byte order mark), UTF-16 with a byte order mark
// (Excel's "Unicode Text", the tab-separated reports of ad platforms) and Windows-1252, the ANSI code page of Excel's CSV in
// Western Europe and the Americas, where € and the typographic quotes sit in bytes that Latin-1 leaves as control characters.
public sealed class TextDecodingTests
{
    private static SpreadsheetImporter<ImportRow> NewImporter() => new(SpreadsheetSchema.For<ImportRow>(s =>
    {
        s.Column(r => r.Product, c => c.Label("Product").Required());
        s.Column(r => r.Currency, c => c.Label("Currency"));
    }));

    [Theory]
    [InlineData("utf-16")]
    [InlineData("utf-16BE")]
    [InlineData("utf-8")]
    public async Task A_text_file_with_a_byte_order_mark_is_decoded_with_its_encoding(string encodingName)
    {
        var encoding = Encoding.GetEncoding(encodingName);
        var bytes = encoding.GetPreamble().Concat(encoding.GetBytes("Product\tCurrency\nCafé crème\t€\n")).ToArray();
        var importer = NewImporter();

        await importer.LoadFileAsync(new MemoryStream(bytes), "report.csv", cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(["Product", "Currency"], importer.Headers);
        Assert.Equal("Café crème", importer.Value(0).Product);
        Assert.Equal("€", importer.Value(0).Currency);
    }

    [Fact]
    public async Task A_UTF16_tab_separated_export_named_xls_is_read_as_text()
    {
        var bytes = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("Product\tCurrency\nThé\tUSD\n")).ToArray();
        var importer = NewImporter();

        await importer.LoadFileAsync(new MemoryStream(bytes), "campaigns.xls", cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("Thé", importer.Value(0).Product);
    }

    [Fact]
    public async Task Bytes_that_are_not_UTF8_are_read_as_Windows_1252()
    {
        // "Prix ‘été’ – 5 €;€" in Windows-1252: 0x91, 0x92, 0x96 and 0x80 are punctuation and the euro sign there.
        byte[] bytes = [.. "Product;Currency\nPrix "u8, 0x91, 0xE9, 0x74, 0xE9, 0x92, 0x20, 0x96, 0x20, 0x35, 0x20, 0x80, (byte)';', 0x80, (byte)'\n'];
        var importer = NewImporter();

        await importer.LoadFileAsync(new MemoryStream(bytes), "prices.csv", cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("Prix ‘été’ – 5 €", importer.Value(0).Product);
        Assert.Equal("€", importer.Value(0).Currency);
    }

    [Fact]
    public async Task A_Windows_1252_text_export_named_xls_is_not_refused_as_binary()
    {
        byte[] bytes = [.. "Product\tCurrency\n5 "u8, 0x80, (byte)'\t', 0x80, (byte)'\n'];
        var importer = NewImporter();

        await importer.LoadFileAsync(new MemoryStream(bytes), "export.xls", cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("5 €", importer.Value(0).Product);
    }

    [Fact]
    public async Task The_five_bytes_Windows_1252_leaves_undefined_are_kept_as_their_Latin1_characters()
    {
        byte[] bytes = [.. "Product;Currency\nA"u8, 0x81, (byte)';', (byte)'B', 0x9D, (byte)'\n'];
        var importer = NewImporter();

        await importer.LoadFileAsync(new MemoryStream(bytes), "odd.csv", cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("A\u0081", importer.Value(0).Product);
        Assert.Equal("B\u009D", importer.Value(0).Currency);
    }
}
