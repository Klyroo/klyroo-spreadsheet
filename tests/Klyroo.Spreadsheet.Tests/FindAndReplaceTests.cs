using Bunit;
using Klyroo.UI;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Klyroo.Spreadsheet.Tests;

// FindAndReplace: a button of the review toolbar shows a panel that calls ReplaceInColumn on a column the user may edit, counts the
// cells first, and tells the live region how many changed. Each changed cell is an edit the row inspector undoes.
public sealed class FindAndReplaceTests : SpreadsheetComponentTests
{
    // The review renders the All filter on each of its renders: a count of the renders of the review itself, not of the panel inside it.
    private int _reviewRenders;

    public FindAndReplaceTests()
    {
        Services.AddKlyrooSpreadsheet(s => s.Texts("en", t => t with
        {
            TabAll = n =>
            {
                _reviewRenders++;
                return SpreadsheetLocales.En.TabAll(n);
            },
        }));
    }

    private const string Toggle = "[data-slot=spreadsheet-replace-toggle]";
    private const string Panel = "[data-slot=spreadsheet-replace]";
    private const string Column = "[data-slot=spreadsheet-replace-column]";
    private const string Find = "[data-slot=spreadsheet-replace-find]";
    private const string With = "[data-slot=spreadsheet-replace-with]";
    private const string Whole = "[data-slot=spreadsheet-replace-whole]";
    private const string Apply = "[data-slot=spreadsheet-replace-apply]";
    private const string Count = "[data-slot=spreadsheet-replace-count]";
    private const string Live = "[data-slot=spreadsheet-live]";

    private static SpreadsheetImporter<ImportRow> ReviewOf(string text, bool cityEditable = true)
    {
        var importer = new SpreadsheetImporter<ImportRow>(SpreadsheetSchema.For<ImportRow>(s =>
        {
            s.Column(r => r.Name, c => c.Key("name").Label("Name").Required());
            s.Column(r => r.City, c => c.Key("city").Label("City").Editable(cityEditable));
            s.Column(r => r.Age, c => c.Key("age").Label("Age"));
        }));
        importer.LoadText(text, "people.csv");
        importer.NextStep();
        return importer;
    }

    private IRenderedComponent<KlySpreadsheetImport> Open(SpreadsheetImporter importer)
    {
        var cut = Render<KlySpreadsheetImport>(p => p.Add(x => x.Importer, importer));
        cut.Find(Toggle).Click();
        return cut;
    }

    private static string? ReferenceId(AngleSharp.Dom.IElement element) => element.GetAttribute("blazor:elementReference");

    [Fact]
    public void It_is_shown_by_default_and_an_app_can_leave_it_out()
    {
        var importer = ReviewOf("Name;City;Age\nAda;Paris;n/a");
        var cut = Render<KlySpreadsheetImport>(p => p.Add(x => x.Importer, importer));
        cut.Find(Toggle).Click();
        Assert.NotEmpty(cut.FindAll(Panel));

        cut.Render(p => p.Add(x => x.FindAndReplace, false));

        Assert.Empty(cut.FindAll(Toggle));
        Assert.Empty(cut.FindAll(Panel));
    }

    [Fact]
    public void The_button_shows_a_named_panel_of_labelled_controls_and_moves_the_focus_to_Find()
    {
        var importer = ReviewOf("Name;City;Age\nAda;Paris;n/a");
        var cut = Render<KlySpreadsheetImport>(p => p.Add(x => x.Importer, importer));
        Assert.Equal("false", cut.Find(Toggle).GetAttribute("aria-expanded"));
        Assert.Null(cut.Find(Toggle).GetAttribute("aria-controls"));
        Assert.Equal("Find and replace", cut.Find(Toggle).TextContent.Trim());

        cut.Find(Toggle).Click();

        var panel = cut.Find(Panel);
        Assert.Equal("true", cut.Find(Toggle).GetAttribute("aria-expanded"));
        Assert.Equal(panel.Id, cut.Find(Toggle).GetAttribute("aria-controls"));
        Assert.Equal("group", panel.GetAttribute("role"));
        Assert.Equal("Replace a value in a column", cut.Find($"#{panel.GetAttribute("aria-labelledby")}").TextContent);
        // Each control is inside the label that names it.
        Assert.Equal("Column", cut.Find(Column).Closest("label")!.QuerySelector("span")!.TextContent);
        Assert.Equal("Find", cut.Find(Find).Closest("label")!.QuerySelector("span")!.TextContent);
        Assert.Equal("Replace with", cut.Find(With).Closest("label")!.QuerySelector("span")!.TextContent);
        Assert.Equal("Match the whole cell", cut.Find(Whole).Closest("label")!.TextContent.Trim());
        Assert.Equal(cut.Find(Count).Id, cut.Find(Apply).GetAttribute("aria-describedby"));
        var focus = JSInterop.VerifyFocusAsyncInvoke();
        Assert.Equal(ReferenceId(cut.Find(Find)), ((ElementReference)focus.Arguments[0]!).Id);

        cut.Find(Toggle).Click();
        Assert.Empty(cut.FindAll(Panel));
    }

    [Fact]
    public void Only_the_columns_the_user_may_edit_are_offered_and_none_hides_the_button()
    {
        var importer = ReviewOf("Name;City;Age\nAda;Paris;36", cityEditable: false);
        var cut = Open(importer);

        Assert.Equal(["name", "age"], cut.FindAll($"{Column} option").Select(o => o.GetAttribute("value")));

        var locked = new SpreadsheetImporter<ImportRow>(SpreadsheetSchema.For<ImportRow>(s => s.Column(r => r.Name, c => c.Editable(false))));
        locked.LoadText("Name\nAda", "people.csv");
        locked.NextStep();
        var none = Render<KlySpreadsheetImport>(p => p.Add(x => x.Importer, locked));
        Assert.Empty(none.FindAll(Toggle));
    }

    [Fact]
    public void The_count_follows_the_search_without_rendering_the_review_table()
    {
        var importer = ReviewOf("Name;City;Age\nAda;Paris;n/a\nBob;Lyon;N/A\nCy;Nice;40\nDee;Lille;");
        var cut = Open(importer);
        cut.Find(Column).Change("age");
        var renders = _reviewRenders;
        Assert.True(renders >= 2);                                                    // the first render, and the one that opened the panel

        Assert.Equal("No cell to change", cut.Find(Count).TextContent);             // the empty cell, by an empty text
        cut.Find(With).Input("0");
        Assert.Equal("1 cell to change", cut.Find(Count).TextContent);              // the empty cell, filled
        cut.Find(Find).Input("n/");
        Assert.Equal("No cell to change", cut.Find(Count).TextContent);
        Assert.True(cut.Find(Apply).HasAttribute("disabled"));
        cut.Find(Find).Input("n/a");
        Assert.Equal("2 cells to change", cut.Find(Count).TextContent);
        Assert.False(cut.Find(Apply).HasAttribute("disabled"));

        cut.Find(Whole).Change(false);                                                // a part of the cell
        cut.Find(Find).Input("");
        Assert.Equal("No cell to change", cut.Find(Count).TextContent);               // nothing to look for
        Assert.True(cut.Find(Apply).HasAttribute("disabled"));

        Assert.Equal(renders, _reviewRenders);
        Assert.Equal(["n/a", "N/A", "40", ""], importer.AllRows.Select(r => r.Cells["age"].Text));
    }

    [Fact]
    public void Replace_all_changes_the_column_announces_it_and_each_cell_can_be_undone()
    {
        var importer = ReviewOf("Name;City;Age\nAda;Paris;n/a\nBob;Lyon;N/A\nCy;Nice;40");
        var cut = Open(importer);
        Assert.Equal(2, importer.InvalidRows.Count);
        cut.Find(Column).Change("age");
        cut.Find(Find).Input("N/A");
        cut.Find(With).Input("0");

        cut.Find(Apply).Click();

        Assert.Equal([0, 0, 40], importer.AllRows.Select(r => importer.Value(r.Index).Age));
        Assert.Empty(importer.InvalidRows);
        Assert.Equal("2 cells replaced", cut.Find(Count).TextContent);
        Assert.True(cut.Find(Apply).HasAttribute("disabled"));                       // nothing left to change
        cut.WaitForAssertion(() => Assert.Equal("2 cells replaced. To import: 3. With errors: 0. Left out: 0.", cut.Find(Live).TextContent.Trim()));
        Assert.Equal(2, cut.FindAll("[data-slot=spreadsheet-cell][data-field=age][data-edited=true]").Count);
        // The focus goes back to Find, as the button it was on is disabled now.
        var focus = JSInterop.VerifyFocusAsyncInvoke(calledTimes: 2);
        Assert.Equal(((ElementReference)focus[0].Arguments[0]!).Id, ((ElementReference)focus[1].Arguments[0]!).Id);   // Find, as when the panel opened

        // The undo of the row inspector brings back the text of the file, cell by cell.
        cut.FindAll("[data-slot=spreadsheet-inspect-button]")[1].Click();
        cut.Find("[data-slot=inspector-revert]").Click();
        Assert.Equal("N/A", importer.AllRows[1].Cells["age"].Text);
        Assert.Equal("0", importer.AllRows[0].Cells["age"].Text);

        // A new search shows its count again.
        cut.Find(Find).Input("n/a");
        Assert.Equal("1 cell to change", cut.Find(Count).TextContent);
    }

    [Fact]
    public void A_part_of_the_cell_is_replaced_in_the_chosen_column()
    {
        var importer = ReviewOf("Name;City;Age\nAda;St. Denis;1\nBob;Lyon;2\nCy;St. Ouen;3");
        var cut = Open(importer);
        cut.Find(Column).Change("city");
        cut.Find(Whole).Change(false);
        cut.Find(Find).Input("st.");
        cut.Find(With).Input("Saint");

        Assert.Equal("2 cells to change", cut.Find(Count).TextContent);
        cut.Find(Apply).Click();

        Assert.Equal(["Saint Denis", "Lyon", "Saint Ouen"], importer.AllRows.Select(r => r.Cells["city"].Text));
    }

    [Fact]
    public void Enter_in_a_text_box_replaces_but_not_the_Enter_of_an_input_method_composition()
    {
        var importer = ReviewOf("Name;City;Age\nAda;Paris;36\nBob;paris;41");
        var cut = Open(importer);
        cut.Find(Column).Change("city");
        cut.Find(Find).Input("paris");
        cut.Find(With).Input("Paris");

        cut.Find(With).KeyDown(new KeyboardEventArgs { Key = "Enter", IsComposing = true });
        Assert.Equal("paris", importer.AllRows[1].Cells["city"].Text);
        cut.Find(Whole).KeyDown(new KeyboardEventArgs { Key = "Enter" });          // only the text boxes replace on Enter
        Assert.Equal("paris", importer.AllRows[1].Cells["city"].Text);

        cut.Find(With).KeyDown(new KeyboardEventArgs { Key = "Enter" });

        Assert.Equal(["Paris", "Paris"], importer.AllRows.Select(r => r.Cells["city"].Text));
        Assert.Equal("1 cell replaced", cut.Find(Count).TextContent);
    }

    [Fact]
    public void Escape_and_Close_close_the_panel_and_give_the_focus_back_to_the_button()
    {
        var importer = ReviewOf("Name;City;Age\nAda;Paris;36");
        // bUnit shows the id of an element until its next render, and the grid keys render the review once more when they start.
        var cut = Render<KlySpreadsheetImport>(p => p.Add(x => x.Importer, importer).Add(x => x.KeyboardNavigation, SpreadsheetKeyboardNavigation.None));
        var toggle = ReferenceId(cut.Find(Toggle));
        cut.Find(Toggle).Click();

        cut.Find(Find).KeyDown(new KeyboardEventArgs { Key = "Escape", IsComposing = true });   // the input method cancels its conversion
        Assert.Single(cut.FindAll(Panel));
        cut.Find(Find).KeyDown(new KeyboardEventArgs { Key = "Escape" });

        Assert.Empty(cut.FindAll(Panel));
        Assert.Equal("false", cut.Find(Toggle).GetAttribute("aria-expanded"));
        var focus = JSInterop.VerifyFocusAsyncInvoke(calledTimes: 2);
        Assert.Equal(toggle, ((ElementReference)focus[1].Arguments[0]!).Id);

        cut.Find(Toggle).Click();
        cut.Find("[data-slot=spreadsheet-replace-close]").Click();
        Assert.Empty(cut.FindAll(Panel));
    }

    [Fact]
    public void The_announcement_ends_when_the_panel_closes_or_a_cell_is_edited()
    {
        var importer = ReviewOf("Name;City;Age\nAda;paris;36");
        var cut = Open(importer);
        cut.Find(Column).Change("city");
        cut.Find(Find).Input("paris");
        cut.Find(With).Input("Paris");
        cut.Find(Apply).Click();
        cut.WaitForAssertion(() => Assert.StartsWith("1 cell replaced. ", cut.Find(Live).TextContent.Trim(), StringComparison.Ordinal));

        cut.Find("[data-slot=spreadsheet-cell][data-field=age] [data-slot=spreadsheet-cell-trigger]").Click();

        cut.WaitForAssertion(() => Assert.Equal("To import: 1. With errors: 0. Left out: 0.", cut.Find(Live).TextContent.Trim()));
    }

    [Fact]
    public void The_announcement_ends_when_the_row_inspector_undoes_a_replaced_cell()
    {
        // The undo changes the counts: the live region reads them again, and must not say once more that the cells were replaced.
        var importer = ReviewOf("Name;City;Age\nAda;St. Denis;36\nBob;N/A;n/a");
        var cut = Open(importer);
        cut.Find(Column).Change("age");
        cut.Find(Find).Input("n/a");
        cut.Find(With).Input("40");
        cut.Find(Apply).Click();
        cut.WaitForAssertion(() => Assert.Equal("1 cell replaced. To import: 2. With errors: 0. Left out: 0.", cut.Find(Live).TextContent.Trim()));

        cut.FindAll("[data-slot=spreadsheet-inspect-button]")[1].Click();
        cut.Find("[data-slot=inspector-revert]").Click();

        Assert.Equal("n/a", importer.AllRows[1].Cells["age"].Text);
        cut.WaitForAssertion(() => Assert.Equal("To import: 1. With errors: 1. Left out: 0.", cut.Find(Live).TextContent.Trim()));
    }

    [Fact]
    public void Leaving_the_review_closes_the_panel()
    {
        var importer = ReviewOf("Name;City;Age\nAda;Paris;36");
        var cut = Open(importer);
        Assert.Single(cut.FindAll(Panel));

        cut.InvokeAsync(() => importer.PreviousStep());
        cut.InvokeAsync(() => importer.NextStep());

        cut.WaitForAssertion(() => Assert.Equal("false", cut.Find(Toggle).GetAttribute("aria-expanded")));
        Assert.Empty(cut.FindAll(Panel));
    }

    [Fact]
    public void The_texts_follow_the_locale()
    {
        var importer = ReviewOf("Name;City;Age\nAda;Paris;n/a\nBob;Lyon;n/a");
        var cut = Render<CascadingValue<KlyLocale>>(p => p
            .Add(x => x.Value, KlyLocales.All.First(l => l.Code == "fr"))
            .AddChildContent<KlySpreadsheetImport>(c => c.Add(x => x.Importer, importer)));

        cut.Find(Toggle).Click();
        cut.Find(Column).Change("age");
        cut.Find(Find).Input("n/a");

        Assert.Equal("Rechercher et remplacer", cut.Find(Toggle).TextContent.Trim());
        Assert.Equal("2 cellules à modifier", cut.Find(Count).TextContent);
        cut.Find(Apply).Click();
        Assert.Equal("2 cellules remplacées", cut.Find(Count).TextContent);
    }
}
