using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using System.Text;

namespace Klyroo.Spreadsheet.Maui.Tests;

// What the Blazor wizard gained and the native one shares: the texts of the 12 locales, the downloads in the separator of the schema, the
// notice of the columns left out, the sizes in KB, the name of the filter group, and the message of a damaged workbook.
public class ParityTests
{
    static ParityTests()
    {
        TestSupport.InstallDispatcher();
        TestSupport.UseInvariantCulture();
    }

    private static readonly string[] Codes = ["en", "fr", "de", "es", "it", "pt", "pt-BR", "nl", "ja", "zh-Hans", "ar", "ru"];

    private static SpreadsheetImporter<Person> NewImporter(char? delimiter = null) =>
        new(SpreadsheetSchema.For<Person>(s =>
        {
            s.Key = "people";
            s.Delimiter = delimiter;
            s.Column(r => r.Name, c => c.Label("Name").Required());
            s.Column(r => r.Email, c => c.Label("Email").Rule(SpreadsheetRule.Email()));
        }));

    private static KlySpreadsheetImport Wizard(SpreadsheetImporter importer) => new() { Importer = importer, Announcer = _ => { } };

    // --- the sets -------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Every_locale_of_Klyroo_UI_has_a_complete_set()
    {
        Assert.Equal(Codes.Order(StringComparer.OrdinalIgnoreCase), SpreadsheetLocales.Tables.Keys.Order(StringComparer.OrdinalIgnoreCase));
        Assert.Equal(["en", "fr", "de"], SpreadsheetLocales.ReviewedCodes);
        var properties = typeof(SpreadsheetTexts).GetProperties(BindingFlags.Public | BindingFlags.Instance);
        Assert.True(properties.Length > 100);
        foreach (var (code, texts) in SpreadsheetLocales.Tables)
        {
            foreach (var property in properties)
            {
                var shown = property.GetValue(texts) switch
                {
                    string s => new[] { s },
                    Func<int, string> f => new[] { f(0), f(1), f(2), f(5), f(21), f(1500) },
                    Func<string, string> f => new[] { f("Office") },
                    Func<string, string, string> f => new[] { f("Office", "A, B") },
                    Func<int, int, string> f => new[] { f(1, 1), f(2, 12), f(1500, 20000) },
                    Func<int, int, int, string> f => new[] { f(1, 1, 1), f(2, 12, 1500) },
                    SpreadsheetIssueTexts issues => new[] { issues.Required },     // its messages are the Issue... properties
                    _ => throw new InvalidOperationException($"{property.Name} has an unexpected type."),
                };
                Assert.All(shown, s => Assert.False(string.IsNullOrWhiteSpace(s), $"{code}.{property.Name}"));
            }
            Assert.Same(SpreadsheetIssueLocales.Tables[code], texts.Issues);     // the messages of the issues are in Core, once
            if (code != "en")
            {
                // A translated set does not fall back to the English text, the native texts included.
                Assert.NotEqual(SpreadsheetLocales.En.Continue, texts.Continue);
                Assert.NotEqual(SpreadsheetLocales.En.ChooseFile, texts.ChooseFile);
                Assert.NotEqual(SpreadsheetLocales.En.Selected, texts.Selected);
                Assert.NotEqual(SpreadsheetLocales.En.ReviewFilters, texts.ReviewFilters);
                Assert.NotEqual(SpreadsheetLocales.En.ColumnLimitNotice(16_384), texts.ColumnLimitNotice(16_384));
                Assert.NotEqual(SpreadsheetLocales.En.FileTooLargeKilobytes(500), texts.FileTooLargeKilobytes(500));
            }
        }
    }

    [Fact]
    public void The_french_set_matches_the_reviewed_texts_of_the_Blazor_package()
    {
        var fr = SpreadsheetLocales.Fr;
        Assert.Equal("Choisir un fichier", fr.ChooseFile);
        Assert.Equal("Sélectionné", fr.Selected);
        Assert.Equal("Seules les 16\u202f384 premières colonnes du fichier sont lues.", fr.ColumnLimitNotice(SpreadsheetSheet.MaxColumns));
        Assert.Contains("500", fr.FileTooLargeKilobytes(500), StringComparison.Ordinal);
        Assert.Contains("Ko", fr.FileTooLargeKilobytes(500), StringComparison.Ordinal);
    }

    [Fact]
    public void The_german_set_matches_the_reviewed_texts_of_the_Blazor_package()
    {
        var de = SpreadsheetLocales.De;
        Assert.Equal("Datei auswählen", de.ChooseFile);
        Assert.Equal("Ausgewählt", de.Selected);
        Assert.Equal("Nur die ersten 16.384 Spalten der Datei werden gelesen.", de.ColumnLimitNotice(SpreadsheetSheet.MaxColumns));
        Assert.Equal("Die Datei ist größer als 500 KB.", de.FileTooLargeKilobytes(500));
    }

    [Theory]
    [InlineData("fr-FR", "fr")]
    [InlineData("fr-CA", "fr")]
    [InlineData("pt-BR", "pt-BR")]
    [InlineData("pt-PT", "pt")]
    [InlineData("zh-CN", "zh-Hans")]
    [InlineData("zh-Hans", "zh-Hans")]
    [InlineData("ar-MA", "ar")]
    [InlineData("en-GB", "en")]
    [InlineData("sv-SE", "en")]
    [InlineData("", "en")]
    public void A_culture_gets_the_set_of_its_language(string culture, string code)
    {
        Assert.Same(SpreadsheetLocales.Tables[code], SpreadsheetLocales.Resolve(new CultureInfo(culture)));
    }

    [Fact]
    public void The_wizard_follows_the_UI_culture_until_the_app_sets_its_texts()
    {
        TestSupport.WithUiCulture("fr-FR", () =>
        {
            Assert.Same(SpreadsheetLocales.Fr, SpreadsheetTexts.Current);
            var wizard = Wizard(NewImporter());
            Assert.Equal(SpreadsheetLocales.Fr.Import, wizard.TitleLabel.Text);
            Assert.Equal("Choisir un fichier", Assert.IsType<ImportFileStep>(wizard.CurrentStepView).ChooseButton!.Text);

            // Texts the app sets win over the culture.
            TestSupport.WithTexts(SpreadsheetLocales.De, () => Assert.Same(SpreadsheetLocales.De, SpreadsheetTexts.Current));
            Assert.Same(SpreadsheetLocales.Fr, SpreadsheetTexts.Current);
        });
        Assert.Same(SpreadsheetLocales.En, SpreadsheetTexts.Current);
        Assert.Throws<ArgumentNullException>(() => SpreadsheetTexts.Current = null!);
    }

    // --- sizes ----------------------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(512L * 1024, "The file is larger than 512 KB.")]
    [InlineData(1500L * 1024, "The file is larger than 1,500 KB.")]
    [InlineData(100L, "The file is larger than 1 KB.")]
    [InlineData(3L * 1024 * 1024, "The file is larger than 3 MB.")]
    public async Task A_limit_that_is_not_whole_megabytes_reads_in_kilobytes(long limit, string expected)
    {
        var importer = NewImporter();
        var wizard = Wizard(importer);
        wizard.MaxFileSize = limit;
        wizard.PickFileAsync = _ => Task.FromResult<SpreadsheetFile?>(new SpreadsheetFile("big.csv", () => Task.FromResult<Stream>(new MemoryStream(new byte[16])), limit + 1));

        await wizard.ChooseFileAsync();

        Assert.False(importer.FileLoaded);
        Assert.Equal(expected, wizard.FileError);
    }

    // --- downloads ------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_downloads_use_the_separator_of_the_schema()
    {
        var importer = NewImporter(';');
        var wizard = Wizard(importer);
        var received = new List<SpreadsheetDownload>();
        wizard.DownloadRequested += (_, file) => received.Add(file);
        importer.LoadText("Name;Email\nAda;not-an-email", "people.csv");

        await wizard.DownloadTemplateAsync();
        await wizard.DownloadInvalidRowsAsync();

        Assert.Equal(["people-template.csv", "people-invalid-rows.csv"], received.Select(f => f.FileName));
        Assert.All(received, f => Assert.Equal(SpreadsheetDownload.CsvMimeType, f.MimeType));
        Assert.Equal(importer.ExportTemplateCsv(';'), received[0].Content);
        Assert.Contains("\"Name\";\"Email\"", received[0].Content, StringComparison.Ordinal);
        Assert.Contains("\"Ada\";\"not-an-email\"", received[1].Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_tab_separated_schema_downloads_tsv_files()
    {
        var importer = NewImporter('\t');
        var wizard = Wizard(importer);
        var received = new List<SpreadsheetDownload>();
        wizard.DownloadRequested += (_, file) => received.Add(file);
        importer.LoadText("Name\tEmail\nAda\tnot-an-email", "people.tsv");

        await wizard.DownloadTemplateAsync();
        await wizard.DownloadInvalidRowsAsync();

        Assert.Equal(["people-template.tsv", "people-invalid-rows.tsv"], received.Select(f => f.FileName));
        Assert.All(received, f => Assert.Equal("text/tab-separated-values;charset=utf-8", f.MimeType));
        Assert.Equal(SpreadsheetDownload.TsvMimeType, received[0].MimeType);
        Assert.Contains("\"Name\"\t\"Email\"", received[0].Content, StringComparison.Ordinal);
        Assert.Contains("\"Ada\"\t\"not-an-email\"", received[1].Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_a_separator_the_downloads_stay_comma_separated()
    {
        var importer = NewImporter();
        var wizard = Wizard(importer);
        var received = new List<SpreadsheetDownload>();
        wizard.DownloadRequested += (_, file) => received.Add(file);

        await wizard.DownloadTemplateAsync();

        var file = Assert.Single(received);
        Assert.Equal("people-template.csv", file.FileName);
        Assert.Equal(importer.ExportTemplateCsv(), file.Content);
    }

    // --- the columns left out -------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_file_wider_than_Excel_shows_the_columns_left_out_on_the_file_columns_and_review_steps()
    {
        var importer = NewImporter(';');
        var wizard = Wizard(importer);
        var notice = SpreadsheetTexts.Current.ColumnLimitNotice(SpreadsheetSheet.MaxColumns);
        Assert.Equal("Only the first 16,384 columns of the file are read.", notice);

        importer.LoadText("Name;Email\nAda;ada@x.test", "narrow.csv");
        Assert.DoesNotContain(notice, TestSupport.Texts(wizard.CurrentStepView!));

        var wide = string.Join(';', new[] { "Name", "Email" }.Concat(Enumerable.Range(0, SpreadsheetSheet.MaxColumns).Select(i => $"c{i}")));
        importer.LoadText(wide + "\nAda;ada@x.test", "wide.csv");
        Assert.True(importer.CurrentSheet!.ColumnsLeftOut);
        Assert.Contains(notice, TestSupport.Texts(Assert.IsType<ImportFileStep>(wizard.CurrentStepView)));

        for (var i = 0; i < 6 && importer.CurrentStepKey != "review"; i++) importer.NextStep();
        Assert.Equal("review", importer.CurrentStepKey);
        Assert.Contains(notice, TestSupport.Texts(Assert.IsType<ImportReviewStep>(wizard.CurrentStepView)));

        importer.GoToStep("columns");
        Assert.Contains(notice, TestSupport.Texts(Assert.IsType<ImportColumnsStep>(wizard.CurrentStepView)));
    }

    // --- the review filters ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_filter_chips_are_a_named_group_and_the_chip_in_use_says_so_in_the_language_of_the_app()
    {
        TestSupport.WithTexts(SpreadsheetLocales.Fr, () =>
        {
            var importer = NewImporter(';');
            var wizard = Wizard(importer);
            importer.LoadText("Name;Email\nAda;ada@x.test\nBob;nope", "people.csv");
            for (var i = 0; i < 6 && importer.CurrentStepKey != "review"; i++) importer.NextStep();
            var review = Assert.IsType<ImportReviewStep>(wizard.CurrentStepView);

            var group = TestSupport.All<FlexLayout>(review).Single(f => SemanticProperties.GetDescription(f) == SpreadsheetLocales.Fr.ReviewFilters);
            var hints = group.Children.Cast<BindableObject>().Select(SemanticProperties.GetHint).ToList();
            Assert.Equal(Enum.GetValues<SpreadsheetReviewTab>().Length, hints.Count);
            Assert.Equal("Sélectionné", Assert.Single(hints, h => h is not null));
        });
    }

    // --- damaged workbooks ----------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_damaged_xlsx_shows_the_message_of_the_reader()
    {
        using var zip = new MemoryStream();
        using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
        {
            await using var entry = await archive.CreateEntry("[Content_Types].xml").OpenAsync(TestSupport.Ct);
            await entry.WriteAsync(Encoding.UTF8.GetBytes("<Types/>"), TestSupport.Ct);
        }
        var bytes = zip.ToArray();
        var importer = NewImporter();
        var wizard = Wizard(importer);
        wizard.PickFileAsync = _ => Task.FromResult<SpreadsheetFile?>(new SpreadsheetFile("broken.xlsx", () => Task.FromResult<Stream>(new MemoryStream(bytes))));

        await wizard.ChooseFileAsync();

        Assert.False(importer.FileLoaded);
        var expected = Assert.Throws<InvalidDataException>(() => SpreadsheetXlsxReader.Read(new MemoryStream(bytes), "broken.xlsx")).Message;
        Assert.Equal(expected, wizard.FileError);
        Assert.Contains(expected, TestSupport.Texts(Assert.IsType<ImportFileStep>(wizard.CurrentStepView)));
    }
}
