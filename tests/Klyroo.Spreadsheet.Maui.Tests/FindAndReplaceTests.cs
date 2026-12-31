namespace Klyroo.Spreadsheet.Maui.Tests;

// The find and replace of the review: a button in the filters shows a panel that calls ReplaceInColumn on a column the user may edit, counts the cells
// before it changes them, and says how many it changed.
public class FindAndReplaceTests
{
    static FindAndReplaceTests()
    {
        TestSupport.InstallDispatcher();
        TestSupport.UseInvariantCulture();
    }

    private static (KlySpreadsheetImport Wizard, SpreadsheetImporter<Person> Importer, List<string> Said) Review(bool nameEditable = true, bool emailEditable = true, bool find = true)
    {
        var importer = new SpreadsheetImporter<Person>(SpreadsheetSchema.For<Person>(s =>
        {
            s.Column(r => r.Name, c => c.Label("Name").Editable(nameEditable));
            s.Column(r => r.Email, c => c.Label("Email").Rule(SpreadsheetRule.Email()).Editable(emailEditable));
        }));
        var said = new List<string>();
        var wizard = new KlySpreadsheetImport { Importer = importer, Announcer = said.Add, FindAndReplace = find };
        importer.LoadText("Name;Email\nAda;n/a\nBob;N/A\nCleo;cleo@x.test", "people.csv");
        while (importer.CurrentStepKey != "review") importer.NextStep();
        return (wizard, importer, said);
    }

    private static ImportReviewStep Step(KlySpreadsheetImport wizard) => Assert.IsType<ImportReviewStep>(wizard.CurrentStepView);

    private static ImportReplacePanel Open(KlySpreadsheetImport wizard)
    {
        TestSupport.Click(Step(wizard).ReplaceToggle!);
        return Step(wizard).ReplacePanel;
    }

    private static void ChooseColumn(ImportReplacePanel panel, string key) =>
        panel.ColumnSelect!.SelectedItem = ((IEnumerable<SheetChoice>)panel.ColumnSelect.ItemsSource!).Single(c => c.Value == key);

    [Fact]
    public void The_button_shows_and_hides_a_panel_of_named_controls()
    {
        var (wizard, _, _) = Review();
        Assert.Equal("Find and replace", Step(wizard).ReplaceToggle!.Text);
        Assert.False(Step(wizard).ReplacePanel.IsVisible);

        var panel = Open(wizard);

        Assert.True(panel.IsVisible);
        Assert.Contains(panel, Step(wizard).Children);
        Assert.Equal("Column", panel.ColumnSelect!.AccessibleName);
        Assert.Equal("Find", panel.Find.AccessibleName);
        Assert.Equal("Replace with", panel.With.AccessibleName);
        Assert.Equal("Match the whole cell", SemanticProperties.GetDescription(panel.WholeCell));
        Assert.True(panel.WholeCell.IsChecked);
        Assert.Equal("Replace all", panel.Apply.Text);

        TestSupport.Click(Step(wizard).ReplaceToggle!);
        Assert.False(panel.IsVisible);
        TestSupport.Click(Step(wizard).ReplaceToggle!);
        TestSupport.Click(panel.CloseButton);
        Assert.False(panel.IsVisible);
    }

    [Fact]
    public void Only_the_columns_the_user_may_edit_are_offered_and_none_hides_the_button()
    {
        var (wizard, _, _) = Review(nameEditable: false);
        var choices = ((IEnumerable<SheetChoice>)Open(wizard).ColumnSelect!.ItemsSource!).Select(c => c.Value);
        Assert.Equal(["Email"], choices);

        var (locked, _, _) = Review(nameEditable: false, emailEditable: false);
        Assert.Null(Step(locked).ReplaceToggle);
        Assert.DoesNotContain(Step(locked).ReplacePanel, Step(locked).Children);
    }

    [Fact]
    public void An_app_can_leave_it_out()
    {
        var (wizard, _, _) = Review(find: false);
        Assert.Null(Step(wizard).ReplaceToggle);

        wizard.FindAndReplace = true;
        var panel = Open(wizard);
        wizard.FindAndReplace = false;

        Assert.Null(Step(wizard).ReplaceToggle);
        Assert.False(panel.IsVisible);
        Assert.DoesNotContain(panel, Step(wizard).Children);
    }

    [Fact]
    public void The_count_follows_the_search_and_Replace_all_changes_the_cells_and_says_how_many()
    {
        var (wizard, importer, said) = Review();
        var panel = Open(wizard);
        ChooseColumn(panel, "Email");
        Assert.Equal("No cell to change", panel.Count.Text);
        Assert.False(panel.Apply.IsEnabled);
        panel.Find.Text = "n/a";
        panel.With.Text = "team@x.test";
        Assert.Equal("2 cells to change", panel.Count.Text);
        Assert.Equal(2, importer.InvalidCount);
        said.Clear();

        TestSupport.Click(panel.Apply);

        Assert.Equal(["team@x.test", "team@x.test", "cleo@x.test"], importer.ReviewPageRows.Select(r => r.Cells["Email"].Text));
        Assert.Equal(0, importer.InvalidCount);
        Assert.Equal("2 cells replaced", panel.Count.Text);
        Assert.False(panel.Apply.IsEnabled);
        var message = Assert.Single(said);
        Assert.StartsWith("2 cells replaced. ", message, StringComparison.Ordinal);
        // The panel, with what the user typed, survives the redraw of the review.
        Assert.Same(panel, Step(wizard).ReplacePanel);
        Assert.True(panel.IsVisible);
        Assert.Equal("Email", ((SheetChoice)panel.ColumnSelect!.SelectedItem!).Value);
        Assert.Equal("n/a", panel.Find.Text);

        panel.Find.Text = "cleo@x.test";
        Assert.Equal("1 cell to change", panel.Count.Text);
    }

    [Fact]
    public void A_part_of_the_cell_can_be_replaced_and_an_empty_part_finds_nothing()
    {
        var (wizard, importer, _) = Review();
        var panel = Open(wizard);
        ChooseColumn(panel, "Email");
        panel.WholeCell.IsChecked = false;
        panel.With.Text = "example.com";
        Assert.False(panel.Apply.IsEnabled);

        panel.Find.Text = "x.test";
        TestSupport.Click(panel.Apply);

        Assert.Equal("cleo@example.com", importer.ReviewPageRows[2].Cells["Email"].Text);
    }

    [Fact]
    public void The_same_result_twice_is_announced_twice_and_an_edit_or_the_end_of_the_review_forgets_it()
    {
        var (wizard, importer, said) = Review();
        var panel = Open(wizard);
        panel.Find.Text = "Ada";
        panel.With.Text = "Eve";
        TestSupport.Click(panel.Apply);
        said.Clear();
        panel.Find.Text = "Eve";
        panel.With.Text = "Ada";
        TestSupport.Click(panel.Apply);
        Assert.StartsWith("1 cell replaced. ", Assert.Single(said), StringComparison.Ordinal);

        wizard.StartCellEdit(0, "Name", "Ada");
        Assert.DoesNotContain("replaced", wizard.LiveMessage, StringComparison.Ordinal);

        TestSupport.Click(panel.CloseButton);
        Open(wizard);
        importer.PreviousStep();
        while (importer.CurrentStepKey != "review") importer.NextStep();
        Assert.False(Step(wizard).ReplacePanel.IsVisible);
    }

    [Fact]
    public void The_texts_are_those_of_the_Blazor_wizard_in_every_language()
    {
        Assert.Equal("Rechercher et remplacer", SpreadsheetLocales.Fr.FindAndReplace);
        Assert.Equal("Suchen und ersetzen", SpreadsheetLocales.De.FindAndReplace);
        foreach (var (code, texts) in SpreadsheetLocales.Tables.Where(t => t.Key != "en"))
        {
            Assert.True(texts.ReplaceAll != SpreadsheetLocales.En.ReplaceAll, code);
            Assert.True(texts.ReplaceHint != SpreadsheetLocales.En.ReplaceHint, code);
            Assert.True(texts.CellsReplaced(3) != SpreadsheetLocales.En.CellsReplaced(3), code);
        }
    }
}
