using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace Klyroo.Spreadsheet;

// The find and replace of the review (KlySpreadsheetImport.FindAndReplace): a column, the text to find, the text to put instead, whole cell
// or part, the number of cells that would change, and Replace all, which calls SpreadsheetImporter.ReplaceInColumn. A component of its own,
// so that a keystroke renders the panel and its count, not the review table. Enter in a text box replaces, Escape closes. Each changed cell
// is an edit that the row inspector undoes.
internal sealed class SpreadsheetReplacePanel : ComponentBase
{
    private string? _fieldKey;
    private string _find = "";
    private string _replacement = "";
    private bool _wholeCell = true;
    private string? _result;
    private bool _focusFind = true;
    private ElementReference _findInput;

    /// <summary>The importer whose review is shown.</summary>
    [Parameter, EditorRequired] public SpreadsheetImporter Importer { get; set; } = default!;

    /// <summary>The texts of the current locale.</summary>
    [Parameter, EditorRequired] public SpreadsheetTexts Texts { get; set; } = default!;

    /// <summary>The id of the panel, named by the button that shows it (<c>aria-controls</c>).</summary>
    [Parameter, EditorRequired] public string Id { get; set; } = "";

    /// <summary>Called with the number of cells changed, after a replacement.</summary>
    [Parameter] public EventCallback<int> OnReplaced { get; set; }

    /// <summary>Called on Close and on Escape.</summary>
    [Parameter] public EventCallback OnClose { get; set; }

    private const string Field = "h-8 rounded-(--klyroo-radius) border border-(--klyroo-border) bg-(--klyroo-bg) px-2 text-xs";
    private const string Label = "flex flex-col gap-1";
    private const string LabelText = "text-(--klyroo-text-muted)";

    // The columns the user may edit: the ones the review lets them change cell by cell.
    private List<SpreadsheetFieldState> Columns() => Importer.Fields.Where(f => f.Column.Editable).ToList();

    private SpreadsheetReplaceMatch Match => _wholeCell ? SpreadsheetReplaceMatch.WholeCell : SpreadsheetReplaceMatch.Part;

    // The cells Replace all would change. A part to find cannot be empty; a whole cell to find can (the empty cells).
    private int Count(string? fieldKey) =>
        fieldKey is null || (!_wholeCell && _find.Length == 0) ? 0 : Importer.CountReplaceInColumn(fieldKey, _find, _replacement, Match);

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        var columns = Columns();
        var fieldKey = columns.Any(f => f.Column.Key == _fieldKey) ? _fieldKey : columns.FirstOrDefault()?.Column.Key;
        var count = Count(fieldKey);
        var titleId = $"{Id}-title";
        var countId = $"{Id}-count";

        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "id", Id);
        builder.AddAttribute(2, "role", "group");
        builder.AddAttribute(3, "aria-labelledby", titleId);
        builder.AddAttribute(4, "class", "flex flex-col gap-2 rounded-(--klyroo-radius) border border-(--klyroo-border) bg-(--klyroo-bg-muted) p-3 text-xs");
        builder.AddAttribute(5, "data-slot", "spreadsheet-replace");
        builder.AddAttribute(6, "onkeydown", EventCallback.Factory.Create<KeyboardEventArgs>(this, OnKeyDown));

        builder.OpenElement(10, "p");
        builder.AddAttribute(11, "id", titleId);
        builder.AddAttribute(12, "class", "m-0 font-semibold text-(--klyroo-text-highlighted)");
        builder.AddAttribute(13, "data-slot", "spreadsheet-replace-title");
        builder.AddContent(14, Texts.ReplaceTitle);
        builder.CloseElement();

        builder.OpenElement(20, "div");
        builder.AddAttribute(21, "class", "flex flex-wrap items-end gap-2");

        // The column
        builder.OpenElement(30, "label");
        builder.AddAttribute(31, "class", Label);
        builder.OpenElement(32, "span");
        builder.AddAttribute(33, "class", LabelText);
        builder.AddContent(34, Texts.ReplaceColumn);
        builder.CloseElement();
        builder.OpenElement(35, "select");
        builder.AddAttribute(36, "class", Field);
        builder.AddAttribute(37, "data-slot", "spreadsheet-replace-column");
        builder.AddAttribute(38, "onchange", EventCallback.Factory.Create<ChangeEventArgs>(this, e => Changed(() => _fieldKey = e.Value?.ToString())));
        foreach (var field in columns)
        {
            builder.OpenElement(39, "option");
            builder.AddAttribute(40, "value", field.Column.Key);
            builder.AddAttribute(41, "selected", field.Column.Key == fieldKey);
            builder.AddContent(42, field.Column.EffectiveLabel);
            builder.CloseElement();
        }
        builder.CloseElement();
        builder.CloseElement();

        // The text to find, and the text to put instead
        TextBox(builder, 50, Texts.ReplaceFind, "spreadsheet-replace-find", _find, value => _find = value, capture: true);
        TextBox(builder, 70, Texts.ReplaceWith, "spreadsheet-replace-with", _replacement, value => _replacement = value, capture: false);

        // Whole cell or part
        builder.OpenElement(90, "label");
        builder.AddAttribute(91, "class", "flex h-8 items-center gap-1.5");
        builder.OpenElement(92, "input");
        builder.AddAttribute(93, "type", "checkbox");
        builder.AddAttribute(94, "checked", _wholeCell);
        builder.AddAttribute(95, "data-slot", "spreadsheet-replace-whole");
        builder.AddAttribute(96, "onchange", EventCallback.Factory.Create<ChangeEventArgs>(this, e => Changed(() => _wholeCell = e.Value is true)));
        builder.CloseElement();
        builder.OpenElement(97, "span");
        builder.AddContent(98, Texts.ReplaceWholeCell);
        builder.CloseElement();
        builder.CloseElement();

        builder.CloseElement();

        builder.OpenElement(100, "div");
        builder.AddAttribute(101, "class", "flex flex-wrap items-center gap-2");

        builder.OpenElement(102, "button");
        builder.AddAttribute(103, "type", "button");
        builder.AddAttribute(104, "disabled", count == 0);
        builder.AddAttribute(105, "aria-describedby", countId);
        builder.AddAttribute(106, "class", "inline-flex h-8 items-center rounded-(--klyroo-radius) bg-(--klyroo-primary) px-3 text-xs font-semibold text-(--klyroo-primary-contrast) hover:opacity-90 disabled:opacity-40");
        builder.AddAttribute(107, "data-slot", "spreadsheet-replace-apply");
        builder.AddAttribute(108, "onclick", EventCallback.Factory.Create(this, ReplaceAsync));
        builder.AddContent(109, Texts.ReplaceAll);
        builder.CloseElement();

        builder.OpenElement(110, "button");
        builder.AddAttribute(111, "type", "button");
        builder.AddAttribute(112, "class", "inline-flex h-8 items-center rounded-(--klyroo-radius) border border-(--klyroo-border) bg-(--klyroo-bg) px-3 text-xs font-semibold text-(--klyroo-text) hover:bg-(--klyroo-bg-muted)");
        builder.AddAttribute(113, "data-slot", "spreadsheet-replace-close");
        builder.AddAttribute(114, "onclick", EventCallback.Factory.Create(this, () => OnClose.InvokeAsync()));
        builder.AddContent(115, Texts.CloseReplace);
        builder.CloseElement();

        // The count, read with the button that applies it. After a replacement, what it changed, until the next change to the search.
        builder.OpenElement(120, "span");
        builder.AddAttribute(121, "id", countId);
        builder.AddAttribute(122, "class", "tabular-nums text-(--klyroo-text-muted)");
        builder.AddAttribute(123, "data-slot", "spreadsheet-replace-count");
        builder.AddContent(124, _result ?? Texts.ReplaceMatches(count));
        builder.CloseElement();

        builder.CloseElement();

        builder.OpenElement(130, "p");
        builder.AddAttribute(131, "class", "m-0 text-(--klyroo-text-muted)");
        builder.AddAttribute(132, "data-slot", "spreadsheet-replace-hint");
        builder.AddContent(133, Texts.ReplaceHint);
        builder.CloseElement();

        builder.CloseElement();
    }

    private void TextBox(RenderTreeBuilder builder, int sequence, string label, string slot, string value, Action<string> set, bool capture)
    {
        builder.OpenRegion(sequence);
        builder.OpenElement(0, "label");
        builder.AddAttribute(1, "class", Label);
        builder.OpenElement(2, "span");
        builder.AddAttribute(3, "class", LabelText);
        builder.AddContent(4, label);
        builder.CloseElement();
        builder.OpenElement(5, "input");
        builder.AddAttribute(6, "type", "text");
        builder.AddAttribute(7, "value", value);
        builder.AddAttribute(8, "class", $"{Field} w-40");
        builder.AddAttribute(9, "data-slot", slot);
        builder.AddAttribute(10, "oninput", EventCallback.Factory.Create<ChangeEventArgs>(this, e => Changed(() => set(e.Value?.ToString() ?? ""))));
        builder.AddAttribute(11, "onkeydown", EventCallback.Factory.Create<KeyboardEventArgs>(this, OnTextKeyDown));
        if (capture) builder.AddElementReferenceCapture(12, element => _findInput = element);
        builder.CloseElement();
        builder.CloseElement();
        builder.CloseRegion();
    }

    // A change to the search shows its count again instead of the result of the last replacement.
    private void Changed(Action change)
    {
        change();
        _result = null;
    }

    private async Task ReplaceAsync()
    {
        var fieldKey = Columns().Any(f => f.Column.Key == _fieldKey) ? _fieldKey : Columns().FirstOrDefault()?.Column.Key;
        if (Count(fieldKey) == 0) return;
        var changed = Importer.ReplaceInColumn(fieldKey!, _find, _replacement, Match);
        _result = Texts.CellsReplaced(changed);
        // The button is disabled now that nothing is left to change, and a disabled button loses the focus: the next search starts in Find.
        _focusFind = true;
        await OnReplaced.InvokeAsync(changed);
    }

    // Escape closes, from any control of the panel. The keys of an input method composition are its own: the Escape that cancels a conversion.
    private Task OnKeyDown(KeyboardEventArgs e) =>
        e.Key == "Escape" && !e.IsComposing && !e.AltKey && !e.CtrlKey && !e.MetaKey && !e.ShiftKey ? OnClose.InvokeAsync() : Task.CompletedTask;

    // Enter in a text box replaces, as the default button of a dialog does; not the Enter that confirms the conversion of an input method.
    private Task OnTextKeyDown(KeyboardEventArgs e) =>
        e.Key == "Enter" && !e.IsComposing && !e.AltKey && !e.CtrlKey && !e.MetaKey && !e.ShiftKey ? ReplaceAsync() : Task.CompletedTask;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!_focusFind) return;
        _focusFind = false;
        try
        {
            await _findInput.FocusAsync();
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or InvalidOperationException or TaskCanceledException)
        {
            // The panel left the page, or the circuit is gone: there is nothing left to focus.
        }
    }
}
