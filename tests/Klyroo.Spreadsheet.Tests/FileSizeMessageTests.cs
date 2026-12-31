using Bunit;
using Klyroo.UI;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Klyroo.Spreadsheet.Tests;

// The size limit is said in megabytes when it is a whole number of them, otherwise in kilobytes: a limit of 500 KB used to read
// "larger than 0 MB".
[PinCulture]
public sealed class FileSizeMessageTests : SpreadsheetComponentTests
{
    public FileSizeMessageTests()
    {
        Services.AddKlyrooSpreadsheet();
    }

    private static SpreadsheetImporter<ImportRow> NewImporter() =>
        new(SpreadsheetSchema.For<ImportRow>(s => s.Column(r => r.Name, c => c.Label("Name"))));

    private string ErrorFor(long maxFileSize, int fileSize)
    {
        var cut = Render<KlySpreadsheetImport>(p => p.Add(x => x.Importer, NewImporter()).Add(x => x.MaxFileSize, maxFileSize));
        cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromBinary(new byte[fileSize], "big.csv"));
        return cut.WaitForElement("[data-slot=spreadsheet-file-error]").TextContent.Trim();
    }

    [Fact]
    public void A_limit_under_a_megabyte_is_said_in_kilobytes()
    {
        Assert.Equal("The file is larger than 500 KB.", ErrorFor(500 * 1024, 600 * 1024));
    }

    [Fact]
    public void A_whole_number_of_megabytes_is_said_in_megabytes()
    {
        Assert.Equal("The file is larger than 2 MB.", ErrorFor(2 * 1024 * 1024, 3 * 1024 * 1024));
    }

    [Fact]
    public void A_limit_between_two_megabytes_is_said_in_kilobytes_with_thousands_grouped()
    {
        Assert.Equal("The file is larger than 1,536 KB.", ErrorFor(1536 * 1024, 2 * 1024 * 1024));
    }

    [Theory]
    [InlineData(500 * 1024, 600 * 1024, "500 KB")]
    [InlineData(2 * 1024 * 1024, 3 * 1024 * 1024, "2 MB")]
    [InlineData(1000, 2048, "1 KB")]
    public async Task The_importer_says_it_the_same_way(int maxBytes, int fileSize, string limit)
    {
        var error = await Assert.ThrowsAsync<InvalidDataException>(() =>
            NewImporter().LoadFileAsync(new MemoryStream(new byte[fileSize]), "big.csv", maxBytes, Xunit.TestContext.Current.CancellationToken));

        Assert.Equal($"The file is larger than {limit}.", error.Message);
    }

    [Fact]
    public void Every_locale_says_a_size_in_kilobytes()
    {
        foreach (var (code, texts) in SpreadsheetLocales.Tables)
        {
            var text = texts.FileTooLargeKilobytes(1536);
            Assert.True(text.Contains('1') && text.Contains("536", StringComparison.Ordinal), $"{code}: {text}");
            if (code != "en") Assert.NotEqual(SpreadsheetLocales.En.FileTooLargeKilobytes(1536), text);
        }
        Assert.Equal("Le fichier dépasse 500 Ko.", SpreadsheetLocales.Fr.FileTooLargeKilobytes(500));
    }

    [Fact]
    public void The_wizard_says_it_in_the_language_of_the_user()
    {
        var cut = Render<CascadingValue<KlyLocale>>(p => p
            .Add(x => x.Value, KlyLocales.Fr)
            .AddChildContent<KlySpreadsheetImport>(c => c.Add(x => x.Importer, NewImporter()).Add(x => x.MaxFileSize, 500 * 1024)));

        cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromBinary(new byte[600 * 1024], "big.csv"));

        Assert.Equal("Le fichier dépasse 500 Ko.", cut.WaitForElement("[data-slot=spreadsheet-file-error]").TextContent.Trim());
    }
}
