using System.Globalization;

namespace Klyroo.Spreadsheet;

/// <summary>How the numbers of an Excel workbook (<c>.xlsx</c>, <c>.xls</c>) are read. See <see cref="SpreadsheetSchema.NumberPrecision"/>.</summary>
public enum SpreadsheetNumberPrecision
{
    /// <summary>
    /// Every digit of the binary value Excel saved: the shortest text that gives that value back (17 significant digits at most). A number computed by a
    /// formula can read <c>0.30000000000000004</c> or <c>14.399999999999999</c>, where Excel shows 0.3 and 14.4. The default.
    /// </summary>
    Exact,

    /// <summary>
    /// A number that is not whole is rounded to 15 significant digits, the precision Excel shows and calculates with: <c>0.30000000000000004</c> reads
    /// <c>0.3</c> and <c>14.399999999999999</c> reads <c>14.4</c>. Whole numbers keep every digit (an identifier of 16 digits is not rounded), and dates,
    /// text and delimited files are not changed.
    /// </summary>
    Excel,
}

// The text of a number cell of a workbook at the precision of the schema.
internal static class SpreadsheetExcelNumber
{
    /// <summary>The digits Excel shows (and calculates with) for a value: 15 significant digits.</summary>
    internal const int Digits = 15;

    // A value that is not whole, at 15 significant digits ("G15": 0.30000000000000004 gives "0.3", 1E-07 stays "1E-07"); null when the value
    // is kept as it is (whole, or not finite).
    internal static string? Rounded(double value) =>
        double.IsFinite(value) && value != Math.Floor(value) ? value.ToString("G15", CultureInfo.InvariantCulture) : null;
}
