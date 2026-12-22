namespace Klyroo.Spreadsheet;

/// <summary>What <see cref="SpreadsheetImporter.ReplaceInColumn"/> looks for in each cell of the column. Letter case is ignored in both.</summary>
public enum SpreadsheetReplaceMatch
{
    /// <summary>The whole cell, spaces around it ignored: <c>N/A</c> finds a cell that reads <c>n/a</c> but not one that reads <c>N/A yet</c>. An empty value finds the empty cells, to fill them.</summary>
    WholeCell,

    /// <summary>Every occurrence inside the cell, the way Find and Replace of a spreadsheet does: <c>St.</c> by <c>Street</c> turns <c>1 Main St.</c> into <c>1 Main Street</c>.</summary>
    Part,
}
