namespace Klyroo.Spreadsheet;

/// <summary>What a workbook reader and <see cref="SpreadsheetImporter"/> do when an Excel cell holds an error value (<c>#REF!</c>, <c>#DIV/0!</c>, <c>#VALUE!</c>, <c>#N/A</c>, <c>#NAME?</c>, <c>#NUM!</c>, <c>#NULL!</c>).</summary>
public enum SpreadsheetExcelErrorPolicy
{
    /// <summary>Record the error cell on the sheet so <see cref="SpreadsheetImporter"/> raises a typed <c>cell.excel-error</c> error issue on that cell (even in a text column). The cell keeps its raw error text for display.</summary>
    TreatAsIssue,

    /// <summary>Replace the error cell with empty text (<c>""</c>), as if the cell were blank.</summary>
    TreatAsEmpty,

    /// <summary>Keep the raw error text (such as <c>#DIV/0!</c>) as a plain cell string, with no special issue. This is the default when no read options are set.</summary>
    KeepRaw,
}

/// <summary>What a workbook reader and <see cref="SpreadsheetImporter"/> do when a formula cell has no cached value (for example <c>&lt;f&gt;</c> without <c>&lt;v&gt;</c> in <c>.xlsx</c>).</summary>
public enum SpreadsheetUncachedFormulaPolicy
{
    /// <summary>Record the uncached formula on the sheet so <see cref="SpreadsheetImporter"/> raises a <c>cell.formula-uncached</c> warning issue on that cell.</summary>
    Warn,

    /// <summary>Record the uncached formula on the sheet so <see cref="SpreadsheetImporter"/> raises a <c>cell.formula-uncached</c> error issue on that cell, blocking the row.</summary>
    Error,

    /// <summary>Ignore uncached formulas and read them as empty text, with no issue. This is the default when no read options are set.</summary>
    Ignore,
}

/// <summary>Options controlling how <see cref="SpreadsheetXlsxReader"/> and <see cref="SpreadsheetXlsReader"/> read Excel workbooks.</summary>
public sealed record SpreadsheetWorkbookReadOptions
{
    /// <summary>The default read options: exact binary numbers, all sheets and rows kept, merged cells left unexpanded, Excel error cells kept as raw text, and uncached formulas ignored.</summary>
    public static SpreadsheetWorkbookReadOptions Default { get; } = new();

    /// <summary>How number cells are read: every digit Excel stored (<see cref="SpreadsheetNumberPrecision.Exact"/>) or the 15 significant digits Excel shows (<see cref="SpreadsheetNumberPrecision.Excel"/>).</summary>
    public SpreadsheetNumberPrecision NumberPrecision { get; init; } = SpreadsheetNumberPrecision.Exact;

    /// <summary>When <see langword="true"/>, hidden and very-hidden worksheets are skipped instead of included in <see cref="SpreadsheetWorkbook.Sheets"/>.</summary>
    public bool SkipHiddenSheets { get; init; }

    /// <summary>When <see langword="true"/>, rows marked hidden in the worksheet are skipped.</summary>
    public bool SkipHiddenRows { get; init; }

    /// <summary>When <see langword="true"/>, the top-left value (and any cell diagnostic) of each merged range is copied into every cell of the merged range, bounded by the reader's cell budget.</summary>
    public bool ExpandMergedCells { get; init; }

    /// <summary>How Excel error cells (<c>t="e"</c>, <c>#REF!</c>, <c>#DIV/0!</c>, <c>#VALUE!</c>, <c>#N/A</c>, <c>#NAME?</c>, <c>#NUM!</c>, <c>#NULL!</c>) are handled. Defaults to <see cref="SpreadsheetExcelErrorPolicy.KeepRaw"/>.</summary>
    public SpreadsheetExcelErrorPolicy ExcelErrorPolicy { get; init; } = SpreadsheetExcelErrorPolicy.KeepRaw;

    /// <summary>How formula cells without a cached value are handled. Defaults to <see cref="SpreadsheetUncachedFormulaPolicy.Ignore"/>.</summary>
    public SpreadsheetUncachedFormulaPolicy UncachedFormulaPolicy { get; init; } = SpreadsheetUncachedFormulaPolicy.Ignore;

    internal void Validate()
    {
        if (!Enum.IsDefined(NumberPrecision))
        {
            throw new ArgumentOutOfRangeException(nameof(NumberPrecision), NumberPrecision, "Not a value of SpreadsheetNumberPrecision.");
        }
        if (!Enum.IsDefined(ExcelErrorPolicy))
        {
            throw new ArgumentOutOfRangeException(nameof(ExcelErrorPolicy), ExcelErrorPolicy, "Not a value of SpreadsheetExcelErrorPolicy.");
        }
        if (!Enum.IsDefined(UncachedFormulaPolicy))
        {
            throw new ArgumentOutOfRangeException(nameof(UncachedFormulaPolicy), UncachedFormulaPolicy, "Not a value of SpreadsheetUncachedFormulaPolicy.");
        }
    }
}

/// <summary>What kind of workbook-level problem a reader found on a cell.</summary>
public enum SpreadsheetCellDiagnosticKind
{
    /// <summary>The cell held an Excel error value (such as <c>#REF!</c>, <c>#DIV/0!</c>, <c>#VALUE!</c>, <c>#N/A</c>, <c>#NAME?</c>).</summary>
    ExcelError,

    /// <summary>The cell held a formula with no cached value, reported as a warning.</summary>
    UncachedFormulaWarning,

    /// <summary>The cell held a formula with no cached value, reported as an error.</summary>
    UncachedFormulaError,
}

/// <summary>A workbook-level problem detected on a specific cell while reading an <c>.xlsx</c> or <c>.xls</c> file.</summary>
/// <param name="RowNumber">The 1-based row number in the source file (matches <see cref="SpreadsheetSheet.RowNumbers"/>).</param>
/// <param name="ColumnIndex">The 0-based column index in the sheet row.</param>
/// <param name="Kind">What problem was detected.</param>
/// <param name="RawText">The raw error text (for example <c>#DIV/0!</c>) or formula text, when available.</param>
public sealed record SpreadsheetCellDiagnostic(
    int RowNumber,
    int ColumnIndex,
    SpreadsheetCellDiagnosticKind Kind,
    string? RawText = null);

/// <summary>Aggregated count of rows affected by one issue kind (<see cref="Field"/> and <see cref="Code"/>).</summary>
/// <param name="Field">The column key the issue relates to, or <see langword="null"/> for whole-row issues.</param>
/// <param name="Code">The stable issue code, such as <c>required</c>, <c>number</c>, <c>cell.excel-error</c> or <c>row.duplicate</c>.</param>
/// <param name="Level">The highest severity observed among rows carrying this issue.</param>
/// <param name="RowCount">The number of distinct rows carrying at least one issue with this <paramref name="Field"/> and <paramref name="Code"/>.</param>
public sealed record SpreadsheetIssueSummary(
    string? Field,
    string Code,
    SpreadsheetIssueLevel Level,
    int RowCount)
{
    /// <summary>The filter key accepted by <see cref="SpreadsheetImporter.SetReviewIssueFilter"/> (<c>fieldKey|code</c> or <c>|code</c>).</summary>
    public string FilterKey => $"{Field}|{Code}";
}

internal static class SpreadsheetExcelErrors
{
    internal static bool IsErrorText(string? value)
    {
        if (string.IsNullOrEmpty(value) || value[0] != '#') return false;
        return value.Trim() switch
        {
            "#NULL!" or "#DIV/0!" or "#VALUE!" or "#REF!" or "#NAME?" or "#NUM!" or "#N/A"
                or "#GETTING_DATA" or "#SPILL!" or "#CALC!" => true,
            _ => false,
        };
    }
}
