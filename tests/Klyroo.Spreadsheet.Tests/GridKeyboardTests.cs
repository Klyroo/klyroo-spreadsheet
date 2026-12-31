using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Klyroo.Spreadsheet.Tests;

/// <summary>
/// The grid keyboard mode of the review table (<see cref="SpreadsheetKeyboardNavigation.Grid"/>): the markup, the call that starts the browser side and the focus that
/// .NET leaves to it. The keys themselves are handled in the browser and tested in tests/js/grid-navigation.test.mjs.
/// </summary>
public sealed class GridKeyboardTests : SpreadsheetComponentTests
{
    private const string Editor = "[data-slot=spreadsheet-cell-editor]";
    private const string AgeTrigger = "[data-slot=spreadsheet-cell][data-field=age] [data-slot=spreadsheet-cell-trigger]";

    public GridKeyboardTests()
    {
        Services.AddKlyrooSpreadsheet();
    }

    private static SpreadsheetImporter<ImportRow> ReviewOf(int rows)
    {
        var importer = new SpreadsheetImporter<ImportRow>(SpreadsheetSchema.For<ImportRow>(s =>
        {
            s.Column(r => r.Name, c => c.Key("name").Label("Name").Required());
            s.Column(r => r.Age, c => c.Key("age").Label("Age"));
        }));
        importer.LoadText("Name;Age\n" + string.Join('\n', Enumerable.Range(0, rows).Select(i => $"P{i};{i}")), "people.csv");
        importer.NextStep();
        return importer;
    }

    private IRenderedComponent<KlySpreadsheetImport> Mount(SpreadsheetImporter<ImportRow> importer, bool grid = true, int pageSize = 50)
    {
        return Render<KlySpreadsheetImport>(p =>
        {
            p.Add(x => x.Importer, importer).Add(x => x.PageSize, pageSize);
            if (!grid) p.Add(x => x.KeyboardNavigation, SpreadsheetKeyboardNavigation.None);
        });
    }

    [Fact]
    public void By_default_the_review_table_is_a_named_aria_grid_and_its_keys_start_in_the_browser()
    {
        var cut = Mount(ReviewOf(3));

        var table = cut.Find("[data-slot=spreadsheet-grid]");
        Assert.Equal("grid", table.GetAttribute("role"));
        Assert.Equal("true", table.GetAttribute("data-kly-grid"));
        Assert.Equal("Rows of the file", table.GetAttribute("aria-label"));
        var keys = cut.Find("[data-slot=spreadsheet-grid-keys]");
        Assert.Equal(keys.Id, table.GetAttribute("aria-describedby"));
        Assert.Contains("F2", keys.TextContent);
        var call = Assert.Single(Module.Invocations["gridNavigation"]);
        Assert.Single(call.Arguments);
    }

    [Fact]
    public void In_the_grid_the_controls_leave_the_Tab_order_to_the_one_the_browser_side_picks()
    {
        var cut = Mount(ReviewOf(3));

        var controls = cut.FindAll("[data-slot=spreadsheet-grid] input, [data-slot=spreadsheet-grid] button");
        Assert.Equal(1 + 3 * (1 + 1 + 2), controls.Count);       // select all, then per row: check box, row number, two values
        Assert.All(controls, c => Assert.Equal("-1", c.GetAttribute("tabindex")));
    }

    [Fact]
    public void Rows_are_numbered_across_the_pages_for_screen_readers()
    {
        var importer = ReviewOf(60);
        var cut = Mount(importer, pageSize: 25);
        Assert.Equal("61", cut.Find("[data-slot=spreadsheet-grid]").GetAttribute("aria-rowcount"));
        Assert.Equal("1", cut.Find("[data-slot=spreadsheet-grid] thead tr").GetAttribute("aria-rowindex"));
        Assert.Equal("2", cut.FindAll("[data-slot=spreadsheet-row]")[0].GetAttribute("aria-rowindex"));

        cut.InvokeAsync(() => importer.SetReviewPage(1));

        cut.WaitForAssertion(() => Assert.Equal("27", cut.FindAll("[data-slot=spreadsheet-row]")[0].GetAttribute("aria-rowindex")));
        Assert.Equal("51", cut.FindAll("[data-slot=spreadsheet-row]")[^1].GetAttribute("aria-rowindex"));
    }

    [Fact]
    public void The_browser_side_is_started_once_whatever_the_renders()
    {
        var importer = ReviewOf(60);
        var cut = Mount(importer, pageSize: 25);
        cut.InvokeAsync(() => importer.SetReviewPage(1));
        cut.InvokeAsync(() => importer.SetReviewTab(SpreadsheetReviewTab.Importable));
        cut.Find(AgeTrigger).Click();

        Assert.Single(Module.Invocations["gridNavigation"]);
    }

    [Fact]
    public void Without_the_grid_keys_the_review_table_is_a_plain_table_and_no_module_is_loaded()
    {
        var cut = Mount(ReviewOf(3), grid: false);

        AssertPlainTable(cut);
        Assert.Empty(JSInterop.Invocations);
    }

    [Fact]
    public void Until_the_browser_side_runs_every_cell_stays_in_the_Tab_order()
    {
        var start = Module.SetupVoid("gridNavigation", _ => true);
        var importer = ReviewOf(3);
        var cut = Mount(importer);
        AssertPlainTable(cut);

        start.SetVoidResult();

        cut.WaitForAssertion(() => Assert.Equal("grid", cut.Find("[data-slot=spreadsheet-grid]").GetAttribute("role")));
        Assert.All(cut.FindAll("[data-slot=spreadsheet-grid] button"), b => Assert.Equal("-1", b.GetAttribute("tabindex")));
    }

    [Fact]
    public async Task A_static_render_is_a_plain_table()
    {
        await using var services = new ServiceCollection().AddLogging().AddKlyrooSpreadsheet().AddSingleton<Microsoft.JSInterop.IJSRuntime>(JSInterop.JSRuntime).BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<Microsoft.Extensions.Logging.ILoggerFactory>());

        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<KlySpreadsheetImport>(ParameterView.FromDictionary(new Dictionary<string, object?> { ["Importer"] = ReviewOf(3) }))).ToHtmlString());

        Assert.Contains("data-slot=\"spreadsheet-grid\"", html);
        Assert.DoesNotContain("role=\"grid\"", html);
        Assert.DoesNotContain("tabindex=\"-1\"", html);
    }

    [Fact]
    public void A_browser_that_cannot_start_the_keys_keeps_a_plain_table_that_works()
    {
        Module.SetupVoid("gridNavigation", _ => true).SetException(new Microsoft.JSInterop.JSException("no module"));
        var importer = ReviewOf(2);
        var cut = Mount(importer);
        AssertPlainTable(cut);

        cut.Find(AgeTrigger).Click();
        cut.Find(Editor).Input("7");
        cut.Find(Editor).KeyDown(new KeyboardEventArgs { Key = "Enter" });

        Assert.Equal(7, importer.Value(0).Age);
        JSInterop.VerifyFocusAsyncInvoke(calledTimes: 2);          // the editor, then the cell again: no browser side moves the focus
    }

    [Fact]
    public void A_cell_that_cannot_be_edited_says_so()
    {
        var importer = new SpreadsheetImporter<ImportRow>(SpreadsheetSchema.For<ImportRow>(s =>
        {
            s.Column(r => r.Name, c => c.Key("name").Label("Name").Editable(false));
            s.Column(r => r.Age, c => c.Key("age").Label("Age"));
        }));
        importer.LoadText("Name;Age\nAda;36\nBob;41", "people.csv");
        importer.NextStep();
        var cut = Mount(importer);

        string?[] ReadOnly(int row) => [.. cut.FindAll($"[data-slot=spreadsheet-row][data-index='{row}'] td").Select(c => c.GetAttribute("aria-readonly"))];
        Assert.Equal([null, null, "true", "true", null], ReadOnly(0));       // check box, row number, status, name, age

        cut.InvokeAsync(() => importer.DiscardRows([0]));

        cut.WaitForAssertion(() => Assert.Equal([null, null, "true", "true", "true"], ReadOnly(0)));
        Assert.Equal([null, null, "true", "true", null], ReadOnly(1));
    }

    private static void AssertPlainTable(IRenderedComponent<KlySpreadsheetImport> cut)
    {
        var table = cut.Find("[data-slot=spreadsheet-grid]");
        Assert.Null(table.GetAttribute("role"));
        Assert.Null(table.GetAttribute("aria-rowcount"));
        Assert.Null(cut.Find("[data-slot=spreadsheet-row]").GetAttribute("aria-rowindex"));
        Assert.Empty(cut.FindAll("[data-slot=spreadsheet-grid-keys]"));
        Assert.All(cut.FindAll("[data-slot=spreadsheet-grid] button, [data-slot=spreadsheet-grid] input"), c => Assert.False(c.HasAttribute("tabindex")));
        Assert.Empty(cut.FindAll("[aria-readonly]"));
    }

    [Theory]
    [InlineData("Enter")]
    [InlineData("Tab")]
    public void A_commit_in_the_grid_mode_leaves_the_focus_to_the_browser_side(string key)
    {
        var importer = ReviewOf(3);
        var cut = Mount(importer);
        cut.Find(AgeTrigger).Click();

        cut.Find(Editor).Input("40");
        cut.Find(Editor).KeyDown(new KeyboardEventArgs { Key = key });

        Assert.Equal(40, importer.Value(0).Age);
        Assert.Empty(cut.FindAll(Editor));
        JSInterop.VerifyFocusAsyncInvoke(calledTimes: 1);          // only the focus that opened the editor: the browser side moves it on
    }

    [Fact]
    public void Escape_in_the_grid_mode_cancels_and_leaves_the_focus_to_the_browser_side()
    {
        var importer = ReviewOf(3);
        var cut = Mount(importer);
        cut.Find(AgeTrigger).Click();

        cut.Find(Editor).Input("40");
        cut.Find(Editor).KeyDown(new KeyboardEventArgs { Key = "Escape" });

        Assert.Equal(0, importer.Value(0).Age);
        Assert.Empty(cut.FindAll(Editor));
        JSInterop.VerifyFocusAsyncInvoke(calledTimes: 1);
    }

    [Fact]
    public void Without_the_grid_mode_Enter_and_Escape_still_put_the_focus_back_on_the_cell()
    {
        var importer = ReviewOf(3);
        var cut = Mount(importer, grid: false);
        cut.Find(AgeTrigger).Click();
        cut.Find(Editor).KeyDown(new KeyboardEventArgs { Key = "Enter" });
        cut.Find(AgeTrigger).Click();
        cut.Find(Editor).KeyDown(new KeyboardEventArgs { Key = "Escape" });

        JSInterop.VerifyFocusAsyncInvoke(calledTimes: 4);          // two editors opened, two returns to the cell
    }

    [Fact]
    public void The_grid_texts_follow_the_locale()
    {
        var cut = Render<CascadingValue<Klyroo.UI.KlyLocale>>(p => p
            .Add(x => x.Value, Klyroo.UI.KlyLocales.All.First(l => l.Code == "fr"))
            .AddChildContent<KlySpreadsheetImport>(c => c
                .Add(x => x.Importer, ReviewOf(1))));

        Assert.Equal("Lignes du fichier", cut.Find("[data-slot=spreadsheet-grid]").GetAttribute("aria-label"));
        Assert.StartsWith("Les flèches", cut.Find("[data-slot=spreadsheet-grid-keys]").TextContent);
    }
}
