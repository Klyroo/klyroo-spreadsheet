using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Klyroo.Spreadsheet.Tests;

// The editor of a review cell keeps what the user types to itself: a keystroke must not render the review table again
// (on Blazor Server, a render of a 50-row page for each key). The value reaches the importer on Enter, Tab or blur.
public sealed class CellEditorTests : SpreadsheetComponentTests
{
    public CellEditorTests()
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

    private const string Editor = "[data-slot=spreadsheet-cell-editor]";
    private const string AgeTrigger = "[data-slot=spreadsheet-cell][data-field=age] [data-slot=spreadsheet-cell-trigger]";

    [Fact]
    public void Typing_in_the_cell_editor_does_not_render_the_review_again()
    {
        var importer = ReviewOf("Name;Age\n" + string.Join('\n', Enumerable.Range(0, 50).Select(i => $"P{i};{i}")));
        var cut = Render<KlySpreadsheetImport>(p => p.Add(x => x.Importer, importer));
        cut.Find(AgeTrigger).Click();
        var renders = cut.RenderCount;

        cut.Find(Editor).Input("4");
        cut.Find(Editor).Input("40");
        cut.Find(Editor).Input("401");

        Assert.Equal(renders, cut.RenderCount);
        Assert.Equal(0, importer.Value(0).Age);                     // nothing reached the importer yet

        cut.Find(Editor).KeyDown(new KeyboardEventArgs { Key = "Enter" });

        Assert.Equal(401, importer.Value(0).Age);
        Assert.Empty(cut.FindAll(Editor));
    }

    [Fact]
    public void The_editor_starts_with_the_text_of_the_cell_and_keeps_the_typed_text_when_the_review_renders()
    {
        var importer = ReviewOf("Name;Age\nAda;36");
        var cut = Render<KlySpreadsheetImport>(p => p.Add(x => x.Importer, importer));
        cut.Find(AgeTrigger).Click();
        Assert.Equal("36", cut.Find(Editor).GetAttribute("value"));
        Assert.Equal("Edit Age", cut.Find(Editor).GetAttribute("aria-label"));

        cut.Find(Editor).Input("37");
        cut.Render();
        cut.Find(Editor).Blur();

        Assert.Equal(37, importer.Value(0).Age);
    }

    [Fact]
    public void Tab_commits_the_typed_text_and_leaves_the_focus_to_the_browser()
    {
        var importer = ReviewOf("Name;Age\nAda;36");
        var cut = Render<KlySpreadsheetImport>(p => p.Add(x => x.Importer, importer));
        cut.Find(AgeTrigger).Click();

        cut.Find(Editor).Input("38");
        cut.Find(Editor).KeyDown(new KeyboardEventArgs { Key = "Tab" });

        Assert.Equal(38, importer.Value(0).Age);
        Assert.Empty(cut.FindAll(Editor));
        JSInterop.VerifyFocusAsyncInvoke(calledTimes: 1);          // only the focus that opened the editor
    }

    [Fact]
    public void A_key_other_than_Enter_Escape_or_Tab_keeps_the_editor_open()
    {
        var importer = ReviewOf("Name;Age\nAda;36");
        var cut = Render<KlySpreadsheetImport>(p => p.Add(x => x.Importer, importer));
        cut.Find(AgeTrigger).Click();

        cut.Find(Editor).KeyDown(new KeyboardEventArgs { Key = "a" });

        Assert.Single(cut.FindAll(Editor));
        Assert.Equal(36, importer.Value(0).Age);
    }

    [Theory]
    [InlineData("Enter")]
    [InlineData("Escape")]
    [InlineData("Tab")]
    public void The_keys_of_an_input_method_composition_neither_commit_nor_cancel(string key)
    {
        var importer = ReviewOf("Name;Age\nAda;36");
        var cut = Render<KlySpreadsheetImport>(p => p.Add(x => x.Importer, importer));
        cut.Find(AgeTrigger).Click();

        cut.Find(Editor).Input("40");
        cut.Find(Editor).KeyDown(new KeyboardEventArgs { Key = key, IsComposing = true });

        Assert.Single(cut.FindAll(Editor));                         // the input method confirmed or cancelled its conversion only
        Assert.Equal(36, importer.Value(0).Age);

        cut.Find(Editor).KeyDown(new KeyboardEventArgs { Key = "Enter" });

        Assert.Equal(40, importer.Value(0).Age);
        Assert.Empty(cut.FindAll(Editor));
    }
}
