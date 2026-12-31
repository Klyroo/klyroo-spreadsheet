using System.Globalization;
using System.Reflection;
using Xunit;

namespace Klyroo.Spreadsheet.Tests;

// The messages of the issues in Core: the two wizards take them from there, and so can an app without either.
[PinCulture]
public sealed class IssueTextsTests
{
    // One issue of every code the library writes, with the arguments it gives.
    private static readonly SpreadsheetRowIssue[] Library =
    [
        .. new (string Code, string[] Args)[]
        {
            ("required", []), ("number", ["Office"]), ("boolean", ["Office"]), ("date", ["Office"]), ("value.unknown", ["Office"]), ("value.not-found", ["Office"]),
            ("value.skipped", ["Office"]), ("row.duplicate", ["12"]), ("row.exists", []), ("row.failed", []), ("pattern", []), ("pattern", ["timeout"]), ("email", []),
            ("min", ["12"]), ("max", ["12"]), ("between", ["12", "34"]), ("cell.excel-error", ["#N/A"]), ("cell.formula-uncached", []),
        }.Select(i => new SpreadsheetRowIssue("Name", i.Code, SpreadsheetIssueLevel.Error, "the English message", i.Args)),
    ];

    [Fact]
    public void Every_issue_of_the_library_has_a_message_in_every_language()
    {
        Assert.Equal(Library.Length, typeof(SpreadsheetIssueTexts).GetProperties(BindingFlags.Public | BindingFlags.Instance).Length);
        Assert.Equal(12, SpreadsheetIssueLocales.Tables.Count);
        foreach (var (code, texts) in SpreadsheetIssueLocales.Tables)
        {
            var messages = Library.Select(texts.Resolve).ToArray();
            Assert.Equal(messages.Length, messages.Distinct().Count());
            Assert.DoesNotContain("the English message", messages);
            for (var i = 0; i < messages.Length; i++)
            {
                Assert.All(Library[i].Args!.Where(a => a != "timeout"), arg => Assert.Contains(arg, messages[i], StringComparison.Ordinal));
                if (code != "en") Assert.NotEqual(SpreadsheetIssueLocales.En.Resolve(Library[i]), messages[i]);
            }
        }
    }

    [Fact]
    public void A_message_of_yours_is_never_replaced()
    {
        Assert.Equal("Mine", SpreadsheetIssueLocales.Fr.Resolve(new SpreadsheetRowIssue("Name", "required", SpreadsheetIssueLevel.Error, "Mine")));
        Assert.Equal("Mine", SpreadsheetIssueLocales.Fr.Resolve(new SpreadsheetRowIssue("Name", "my.code", SpreadsheetIssueLevel.Error, "Mine", [])));
        Assert.Throws<ArgumentNullException>(() => SpreadsheetIssueLocales.Fr.Resolve(null!));
    }

    [Theory]
    [InlineData("fr-CA", "fr")]
    [InlineData("pt-BR", "pt-BR")]
    [InlineData("pt-PT", "pt")]
    [InlineData("zh-CN", "zh-Hans")]
    [InlineData("sv-SE", "en")]
    public void A_culture_gets_the_messages_of_its_language(string culture, string code) =>
        Assert.Same(SpreadsheetIssueLocales.Tables[code], SpreadsheetIssueLocales.Resolve(CultureInfo.GetCultureInfo(culture)));

    [Fact]
    public void Without_a_wizard_the_invalid_rows_are_exported_in_the_language_of_the_user()
    {
        var importer = new SpreadsheetImporter<ImportRow>(SpreadsheetSchema.For<ImportRow>(s => s.Column(r => r.Age)));
        importer.LoadText("Age\nx", "ages.csv");

        Assert.Contains("«\u00a0x\u00a0» n’est pas un nombre", importer.ExportInvalidRowsCsv(SpreadsheetIssueLocales.Resolve(CultureInfo.GetCultureInfo("fr-FR")).Resolve), StringComparison.Ordinal);
    }

    [Fact]
    public void A_wizard_changes_one_message_without_touching_the_shared_set()
    {
        var texts = SpreadsheetLocales.Fr with { IssueRowExists = "Cette référence existe déjà", IssueMin = min => $"au moins {min}" };

        Assert.Equal("Cette référence existe déjà", texts.ResolveIssue(Library.Single(i => i.Code == "row.exists")));
        Assert.Equal("au moins 12", texts.ResolveIssue(Library.Single(i => i.Code == "min")));
        Assert.Equal("Déjà enregistrée", SpreadsheetLocales.Fr.IssueRowExists);
        Assert.Equal(SpreadsheetIssueLocales.Fr.Required, texts.IssueRequired);
        Assert.Equal("Taken", (SpreadsheetLocales.Fr with { Issues = SpreadsheetIssueLocales.De with { RowExists = "Taken" } }).IssueRowExists);
    }

    // The message of the issue itself is the English text, so an app that shows Message reads like the wizard in English.
    [Fact]
    public async Task The_message_an_importer_gives_is_the_one_of_the_english_set()
    {
        using var file = XlsxHostileFileTests.Xlsx(
            ("xl/workbook.xml", """<workbook xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="S" sheetId="1" r:id="rId1"/></sheets></workbook>"""),
            ("xl/_rels/workbook.xml.rels", """<Relationships><Relationship Id="rId1" Target="worksheets/sheet1.xml"/></Relationships>"""),
            ("xl/worksheets/sheet1.xml", """<worksheet><sheetData><row><c t="str"><v>Name</v></c><c t="str"><v>Age</v></c></row><row><c t="e"><v>#REF!</v></c><c><f>1+1</f></c></row></sheetData></worksheet>"""));
        var importer = new SpreadsheetImporter<ImportRow>(SpreadsheetSchema.For<ImportRow>(s =>
        {
            s.WorkbookReadOptions = new() { ExcelErrorPolicy = SpreadsheetExcelErrorPolicy.TreatAsIssue, UncachedFormulaPolicy = SpreadsheetUncachedFormulaPolicy.Error };
            s.Column(r => r.Name);
            s.Column(r => r.Age, c => c.Required());
        }));
        await importer.LoadFileAsync(file, "e.xlsx", cancellationToken: TestContext.Current.CancellationToken);

        var issues = importer.AllRows[0].Issues;
        Assert.Equal(["cell.excel-error", "cell.formula-uncached"], issues.Select(i => i.Code));
        Assert.All(issues, i => Assert.Equal(i.Message, SpreadsheetIssueLocales.En.Resolve(i)));
        Assert.Equal("Le fichier contient l’erreur #REF!", SpreadsheetLocales.Fr.ResolveIssue(issues[0]));
    }
}
