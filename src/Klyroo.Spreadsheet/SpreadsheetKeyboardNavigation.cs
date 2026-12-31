namespace Klyroo.Spreadsheet;

/// <summary>How the keyboard moves through the review table of a <see cref="KlySpreadsheetImport"/>. See <see cref="KlySpreadsheetImport.KeyboardNavigation"/>.</summary>
public enum SpreadsheetKeyboardNavigation
{
    /// <summary>The review table is a plain table: every check box and cell is a stop of the Tab key, and Enter opens the editor of a cell.</summary>
    None,

    /// <summary>
    /// The review table is an ARIA grid (<c>role="grid"</c>) with one cell in the Tab order, edited the way a spreadsheet is: the arrows move from cell to cell, Home and End
    /// to the ends of the row (with Ctrl, of the page), PageUp and PageDown by a screen of rows and, from the first or last row, to the previous or next page. Enter or F2 edits
    /// a cell, typing a character starts editing with that character, Enter commits and moves down, Tab commits and moves right, and Escape cancels. The default.
    /// </summary>
    Grid,
}
