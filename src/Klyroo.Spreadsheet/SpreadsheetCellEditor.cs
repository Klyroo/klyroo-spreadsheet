using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace Klyroo.Spreadsheet;

// The text box that replaces a review cell while the user edits it. It keeps the typed text to itself and never renders again
// after its first render, so a keystroke does not render the review table (a page of rows) again; the text reaches the wizard
// on Enter, Tab or blur. It takes the focus when it opens.
internal sealed class SpreadsheetCellEditor : ComponentBase
{
    private string _text = "";
    private ElementReference _input;

    /// <summary>The text of the cell when the editor opens. Later values are ignored: the editor owns the text while it is open.</summary>
    [Parameter] public string Text { get; set; } = "";

    /// <summary>The accessible name of the text box.</summary>
    [Parameter] public string Label { get; set; } = "";

    /// <summary>Called with the typed text and whether the focus should go back to the cell (Enter) or stay where the browser puts it (Tab, blur).</summary>
    [Parameter] public EventCallback<(string Text, bool Refocus)> OnCommit { get; set; }

    /// <summary>Called on Escape.</summary>
    [Parameter] public EventCallback OnCancel { get; set; }

    protected override void OnInitialized() => _text = Text;

    protected override bool ShouldRender() => false;

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenElement(0, "input");
        builder.AddAttribute(1, "type", "text");
        builder.AddAttribute(2, "value", _text);
        builder.AddAttribute(3, "aria-label", Label);
        builder.AddAttribute(4, "class", "h-7 w-full rounded border border-(--klyroo-primary-text) bg-(--klyroo-bg) px-2 text-xs");
        builder.AddAttribute(5, "data-slot", "spreadsheet-cell-editor");
        builder.AddAttribute(6, "oninput", EventCallback.Factory.Create<ChangeEventArgs>(this, e => _text = e.Value?.ToString() ?? ""));
        builder.AddAttribute(7, "onkeydown", EventCallback.Factory.Create<KeyboardEventArgs>(this, OnKeyDown));
        builder.AddAttribute(8, "onblur", EventCallback.Factory.Create<FocusEventArgs>(this, () => OnCommit.InvokeAsync((_text, false))));
        builder.AddElementReferenceCapture(9, element => _input = element);
        builder.CloseElement();
    }

    // The keys of a composition (an input method editor, a dead key) are the input method's: the Enter that confirms a conversion
    // and the Escape that cancels it must not commit or cancel the cell. Safari, which ends the composition before that keydown,
    // is handled in the grid mode by klyroo-spreadsheet.js (keyCode 229), which .NET does not receive.
    private Task OnKeyDown(KeyboardEventArgs e) => e.IsComposing ? Task.CompletedTask : e.Key switch
    {
        "Enter" => OnCommit.InvokeAsync((_text, true)),
        "Escape" => OnCancel.InvokeAsync(),
        "Tab" => OnCommit.InvokeAsync((_text, false)),     // the browser moves the focus to the next control itself
        _ => Task.CompletedTask,
    };

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender) return;
        try
        {
            await _input.FocusAsync();
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or InvalidOperationException or TaskCanceledException)
        {
            // The editor left the page, or the circuit is gone: there is nothing left to focus.
        }
    }
}
