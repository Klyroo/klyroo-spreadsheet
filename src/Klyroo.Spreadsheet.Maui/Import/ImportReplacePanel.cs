namespace Klyroo.Spreadsheet.Maui;

/// <summary>
/// The find and replace of the review (<see cref="KlySpreadsheetImport.FindAndReplace"/>): a column, the text to find, the text to put instead, whole cell or part, the
/// number of cells that would change, and Replace all, which calls <see cref="SpreadsheetImporter.ReplaceInColumn"/>. The review step keeps one for as long as it is
/// shown, so what the user typed survives its redraws, and typing updates the count alone.
/// </summary>
internal sealed class ImportReplacePanel : Border
{
    private readonly KlySpreadsheetImport _owner;
    private readonly Label _title = SheetUi.NewLabel(13, KlyMauiTheme.TextHighlighted, FontAttributes.Bold);
    private readonly Label _columnLabel = SheetUi.NewLabel(12, KlyMauiTheme.TextMuted);
    private readonly Label _findLabel = SheetUi.NewLabel(12, KlyMauiTheme.TextMuted);
    private readonly Label _withLabel = SheetUi.NewLabel(12, KlyMauiTheme.TextMuted);
    private readonly Label _wholeLabel = SheetUi.NewLabel(12, KlyMauiTheme.Text);
    private readonly Label _hint = SheetUi.NewLabel(12, KlyMauiTheme.TextMuted);
    private readonly ContentView _columnHost = new();
    private string? _fieldKey;
    private string? _result;

    public ImportReplacePanel(KlySpreadsheetImport owner)
    {
        _owner = owner;
        IsVisible = false;
        StrokeThickness = 1;
        Padding = new Thickness(12);
        HorizontalOptions = LayoutOptions.Fill;
        this.SetRadius(KlyMauiTheme.RadiusOf(1));
        this.SetStroke(KlyMauiTheme.Border);
        this.SetThemeColor(BackgroundColorProperty, KlyMauiTheme.BackgroundMuted);
        SemanticProperties.SetHeadingLevel(_title, SemanticHeadingLevel.Level3);

        // The return key goes on to the next box, then closes the keyboard: it does not replace, since the count is under the keyboard.
        Find.TextChanged += (_, _) => Changed();
        With.TextChanged += (_, _) => Changed();
        WholeCell.CheckedChanged += (_, _) => Changed();
        WholeCell.SetThemeColor(CheckBox.ColorProperty, KlyMauiTheme.Resolve(KlyColor.Primary).Fill);
        SheetUi.Tap(_wholeLabel, () => WholeCell.IsChecked = !WholeCell.IsChecked);
        _wholeLabel.VerticalOptions = LayoutOptions.Center;
        Count.VerticalOptions = LayoutOptions.Center;

        Apply = SheetUi.Button(null, KlyButtonVariant.Solid, KlyColor.Primary, Replace);
        CloseButton = SheetUi.Button(null, KlyButtonVariant.Outline, KlyColor.Neutral, Close);
        Content = new VerticalStackLayout
        {
            Spacing = 8,
            Children =
            {
                _title,
                Labelled(_columnLabel, _columnHost),
                Labelled(_findLabel, Find),
                Labelled(_withLabel, With),
                new HorizontalStackLayout { Spacing = 4, Children = { WholeCell, _wholeLabel } },
                new HorizontalStackLayout { Spacing = 8, Children = { Apply, CloseButton, Count } },
                _hint,
            },
        };
    }

    public KlySelect? ColumnSelect { get; private set; }
    public KlyInput Find { get; } = new() { Size = KlySize.Sm, ReturnType = ReturnType.Next };
    public KlyInput With { get; } = new() { Size = KlySize.Sm, ReturnType = ReturnType.Done };
    public CheckBox WholeCell { get; } = new() { IsChecked = true, VerticalOptions = LayoutOptions.Center };
    public Label Count { get; } = SheetUi.NewLabel(12, KlyMauiTheme.TextMuted);
    public KlyButton Apply { get; }
    public KlyButton CloseButton { get; }

    private SpreadsheetReplaceMatch Match => WholeCell.IsChecked ? SpreadsheetReplaceMatch.WholeCell : SpreadsheetReplaceMatch.Part;

    /// <summary>The columns the user may edit: the ones the review lets them change cell by cell.</summary>
    public static IEnumerable<SpreadsheetFieldState> Columns(SpreadsheetImporter importer) => importer.Fields.Where(f => f.Column.Editable);

    public void Toggle()
    {
        if (IsVisible)
        {
            Close();
            return;
        }
        IsVisible = true;
        Refresh();
    }

    public void Close()
    {
        IsVisible = false;
        _result = null;
        _owner.ReplacedAnnouncement = null;
    }

    /// <summary>Shows the texts, the columns and the count again, after a change of the importer or of the texts.</summary>
    public void Refresh()
    {
        if (!IsVisible || _owner.Importer is not { } importer) return;
        var texts = KlySpreadsheetImport.T;
        _title.Text = texts.ReplaceTitle;
        _columnLabel.Text = texts.ReplaceColumn;
        _findLabel.Text = Find.AccessibleName = texts.ReplaceFind;
        _withLabel.Text = With.AccessibleName = texts.ReplaceWith;
        _wholeLabel.Text = texts.ReplaceWholeCell;
        SemanticProperties.SetDescription(WholeCell, texts.ReplaceWholeCell);
        _hint.Text = texts.ReplaceHint;
        Apply.Text = texts.ReplaceAll;
        CloseButton.Text = texts.CloseReplace;

        var choices = Columns(importer).Select(f => new SheetChoice(f.Column.Key, f.Column.EffectiveLabel)).ToList();
        var selected = choices.FirstOrDefault(c => c.Value == _fieldKey) ?? choices.FirstOrDefault();
        _fieldKey = selected?.Value;
        ColumnSelect = SheetUi.Select(choices, selected, texts.ReplaceColumn, c =>
        {
            _fieldKey = c.Value;
            Changed();
        });
        _columnHost.Content = ColumnSelect;
        ShowCount();
    }

    // A change to the search shows its count again instead of the result of the last replacement.
    private void Changed()
    {
        _result = null;
        ShowCount();
    }

    private void ShowCount()
    {
        if (_owner.Importer is not { } importer) return;
        var texts = KlySpreadsheetImport.T;
        var count = Matches(importer);
        Apply.IsEnabled = count > 0;
        Count.Text = _result ?? texts.ReplaceMatches(count);
        SemanticProperties.SetHint(Apply, texts.ReplaceMatches(count));
    }

    // The cells Replace all would change. A part to find cannot be empty; a whole cell to find can (the empty cells).
    private int Matches(SpreadsheetImporter importer) =>
        _fieldKey is null || (!WholeCell.IsChecked && string.IsNullOrEmpty(Find.Text)) ? 0 : importer.CountReplaceInColumn(_fieldKey, Find.Text ?? "", With.Text ?? "", Match);

    private void Replace()
    {
        if (_owner.Importer is not { } importer || Matches(importer) is not (> 0 and var count)) return;
        // Set first: the change draws the wizard again, which announces the result with the new counts in one message.
        _result = KlySpreadsheetImport.T.CellsReplaced(count);
        _owner.AnnounceReplaced(_result);
        importer.ReplaceInColumn(_fieldKey!, Find.Text ?? "", With.Text ?? "", Match);
    }

    private static VerticalStackLayout Labelled(Label label, View control)
    {
        // The control has the same accessible name.
        AutomationProperties.SetIsInAccessibleTree(label, false);
        return new VerticalStackLayout { Spacing = 4, Children = { label, control } };
    }
}
