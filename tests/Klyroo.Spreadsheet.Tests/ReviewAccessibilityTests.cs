using System.Collections;
using System.Reflection;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Klyroo.Spreadsheet.Tests;

public sealed class ReviewAccessibilityTests : SpreadsheetComponentTests
{
    public ReviewAccessibilityTests()
    {
        Services.AddKlyrooSpreadsheet();
    }

    private static SpreadsheetImporter<ImportRow> ReviewOf(string text)
    {
        var importer = new SpreadsheetImporter<ImportRow>(SpreadsheetSchema.For<ImportRow>(s =>
        {
            s.Column(r => r.Name, c => c.Key("name").Label("Name").Required());
            s.Column(r => r.Age, c => c.Key("age").Label("Age"));
        }));
        importer.LoadText(text, "people.csv");
        importer.NextStep();
        return importer;
    }

    private static string? ReferenceId(AngleSharp.Dom.IElement element) => element.GetAttribute("blazor:elementReference");

    [Fact]
    public void Opening_a_cell_moves_the_focus_into_its_editor()
    {
        var importer = ReviewOf("Name;Age\nAda;36");
        var cut = Render<KlySpreadsheetImport>(p => p.Add(x => x.Importer, importer));

        cut.Find("[data-slot=spreadsheet-cell][data-field=age] [data-slot=spreadsheet-cell-trigger]").Click();

        var focus = JSInterop.VerifyFocusAsyncInvoke();
        Assert.Equal(ReferenceId(cut.Find("[data-slot=spreadsheet-cell-editor]")), ((ElementReference)focus.Arguments[0]!).Id);
    }

    [Theory]
    [InlineData("Enter", "40")]
    [InlineData("Escape", "36")]
    public void Without_the_grid_keys_Enter_and_Escape_give_the_focus_back_to_the_cell(string key, string expectedAge)
    {
        var importer = ReviewOf("Name;Age\nAda;36");
        var cut = Render<KlySpreadsheetImport>(p => p.Add(x => x.Importer, importer).Add(x => x.KeyboardNavigation, SpreadsheetKeyboardNavigation.None));
        cut.Find("[data-slot=spreadsheet-cell][data-field=age] [data-slot=spreadsheet-cell-trigger]").Click();

        cut.Find("[data-slot=spreadsheet-cell-editor]").Input("40");
        cut.Find("[data-slot=spreadsheet-cell-editor]").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = key });

        Assert.Empty(cut.FindAll("[data-slot=spreadsheet-cell-editor]"));
        Assert.Equal(int.Parse(expectedAge, System.Globalization.CultureInfo.InvariantCulture), importer.Value(0).Age);
        var focus = JSInterop.VerifyFocusAsyncInvoke(calledTimes: 2);
        var trigger = cut.Find("[data-slot=spreadsheet-cell][data-field=age] [data-slot=spreadsheet-cell-trigger]");
        Assert.Equal(ReferenceId(trigger), ((ElementReference)focus[1].Arguments[0]!).Id);
    }

    [Fact]
    public void A_click_elsewhere_commits_without_taking_the_focus_back()
    {
        var importer = ReviewOf("Name;Age\nAda;36");
        var cut = Render<KlySpreadsheetImport>(p => p.Add(x => x.Importer, importer));
        cut.Find("[data-slot=spreadsheet-cell][data-field=age] [data-slot=spreadsheet-cell-trigger]").Click();

        cut.Find("[data-slot=spreadsheet-cell-editor]").Input("41");
        cut.Find("[data-slot=spreadsheet-cell-editor]").Blur();

        Assert.Equal(41, importer.Value(0).Age);
        JSInterop.VerifyFocusAsyncInvoke(calledTimes: 1);
    }

    [Fact]
    public void The_issue_of_a_cell_is_part_of_its_accessible_name()
    {
        var importer = ReviewOf("Name;Age\nAda;old");
        var cut = Render<KlySpreadsheetImport>(p => p.Add(x => x.Importer, importer));

        var trigger = cut.Find("[data-slot=spreadsheet-cell][data-field=age] [data-slot=spreadsheet-cell-trigger]");
        var hidden = trigger.QuerySelector("[data-slot=spreadsheet-cell-issue]");

        Assert.NotNull(hidden);
        Assert.Contains("sr-only", hidden.ClassList);
        Assert.Equal(trigger.GetAttribute("title"), hidden.TextContent);
        Assert.Null(cut.Find("[data-slot=spreadsheet-cell][data-field=name] [data-slot=spreadsheet-cell-trigger]").QuerySelector("[data-slot=spreadsheet-cell-issue]"));
    }

    [Fact]
    public void The_review_filters_are_toggle_buttons_and_not_tabs_without_panels()
    {
        var importer = ReviewOf("Name;Age\nAda;36\nGrace;x");
        var cut = Render<KlySpreadsheetImport>(p => p.Add(x => x.Importer, importer));

        Assert.Empty(cut.FindAll("[role=tablist], [role=tab]"));
        var tabs = cut.FindAll("[data-slot=spreadsheet-review-tab]");
        Assert.Equal(["true", "false", "false", "false"], tabs.Select(t => t.GetAttribute("aria-pressed")));

        cut.Find("[data-slot=spreadsheet-review-tab][data-tab=invalid]").Click();

        Assert.Equal("true", cut.Find("[data-slot=spreadsheet-review-tab][data-tab=invalid]").GetAttribute("aria-pressed"));
        Assert.Equal("false", cut.Find("[data-slot=spreadsheet-review-tab][data-tab=all]").GetAttribute("aria-pressed"));
    }

    [Fact]
    public void The_group_of_filters_has_a_name_in_every_locale()
    {
        var importer = ReviewOf("Name;Age\nAda;36");
        var cut = Render<KlySpreadsheetImport>(p => p.Add(x => x.Importer, importer));

        var group = cut.Find("[data-slot=spreadsheet-review-filters]");

        Assert.Equal("group", group.GetAttribute("role"));
        Assert.Equal("Rows to show", group.GetAttribute("aria-label"));
        Assert.Equal("Lignes à afficher", SpreadsheetLocales.Fr.ReviewFilters);
        foreach (var (code, texts) in SpreadsheetLocales.Tables)
        {
            if (code != "en") Assert.NotEqual(SpreadsheetLocales.En.ReviewFilters, texts.ReviewFilters);
        }
    }

    // The accessible name of an element named by aria-labelledby: the texts of the elements it lists, in order, joined by a space.
    private static string LabelledName(IRenderedComponent<KlySpreadsheetImport> cut, AngleSharp.Dom.IElement element) =>
        string.Join(' ', (element.GetAttribute("aria-labelledby") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(id => cut.Find($"[id='{id}']").TextContent.Trim()));

    [Fact]
    public void The_pager_of_two_reviews_on_one_page_is_named_after_the_title_of_each()
    {
        // Two navigation landmarks named "Pagination" cannot be told apart (axe: landmark-unique): the pager is named by its text and the title of the wizard.
        var people = Render<KlySpreadsheetImport>(p => p.Add(x => x.Importer, ReviewOf("Name;Age\nAda;36")).Add(x => x.Title, "Import people"));
        var contacts = Render<KlySpreadsheetImport>(p => p.Add(x => x.Importer, ReviewOf("Name;Age\nGrace;45")));

        var first = people.Find("nav[data-slot=spreadsheet-pager]");
        var second = contacts.Find("nav[data-slot=spreadsheet-pager]");

        Assert.Null(first.GetAttribute("aria-label"));
        Assert.Equal("Pagination Import people", LabelledName(people, first));
        // Without a title, the default title of the locale.
        Assert.Equal("Pagination Import", LabelledName(contacts, second));
        Assert.NotEqual(first.GetAttribute("aria-labelledby"), second.GetAttribute("aria-labelledby"));
    }

    // The component keeps a reference to each cell button it rendered, to give the focus back after an edit. Moving through the
    // pages must not pile them up: it keeps those of the page shown.
    private static int CellReferences(IRenderedComponent<KlySpreadsheetImport> cut) =>
        ((ICollection)typeof(KlySpreadsheetImport).GetField("_cellTriggers", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(cut.Instance)!).Count;

    [Fact]
    public void Moving_through_the_pages_keeps_the_references_of_one_page_and_the_focus_still_comes_back()
    {
        var importer = ReviewOf("Name;Age\n" + string.Join('\n', Enumerable.Range(0, 120).Select(i => $"P{i};{i}")));
        var cut = Render<KlySpreadsheetImport>(p => p.Add(x => x.Importer, importer).Add(x => x.KeyboardNavigation, SpreadsheetKeyboardNavigation.None));
        var perPage = importer.ReviewPageSize * importer.Fields.Count;
        Assert.Equal(perPage, CellReferences(cut));

        cut.Find("[data-slot=spreadsheet-pager-last]").Click();       // 20 rows
        cut.Find("[data-slot=spreadsheet-pager-prev]").Click();       // 50 rows again, 30 of them new buttons
        cut.Find("[data-slot=spreadsheet-pager-first]").Click();

        Assert.InRange(CellReferences(cut), 0, perPage);

        cut.Find("[data-slot=spreadsheet-pager-next]").Click();
        cut.Find(AgeOfRow(60)).Click();
        cut.Find("[data-slot=spreadsheet-cell-editor]").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Enter" });

        var focus = JSInterop.VerifyFocusAsyncInvoke(calledTimes: 2);
        Assert.Equal(ReferenceId(cut.Find(AgeOfRow(60))), ((ElementReference)focus[1].Arguments[0]!).Id);
        Assert.InRange(CellReferences(cut), 0, perPage);
    }

    private static string AgeOfRow(int index) => $"[data-slot=spreadsheet-row][data-index='{index}'] [data-slot=spreadsheet-cell][data-field=age] [data-slot=spreadsheet-cell-trigger]";
}
