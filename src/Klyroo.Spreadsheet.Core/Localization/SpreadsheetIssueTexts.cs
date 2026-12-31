namespace Klyroo.Spreadsheet;

/// <summary>
/// The messages of the issues the library writes, in one language. The defaults are English; <see cref="SpreadsheetIssueLocales"/> has the other languages. Build a variant with a
/// <see langword="with"/> expression. <c>SpreadsheetTexts.Issues</c> of the Blazor and the native wizard holds one.
/// </summary>
public sealed record SpreadsheetIssueTexts
{
    /// <summary>The message of the <c>required</c> issue (<c>"Required value is missing"</c>).</summary>
    public string Required { get; init; } = "Required value is missing";

    /// <summary>The message of the <c>number</c> issue, given the cell text (<c>"\"abc\" is not a number"</c>).</summary>
    public Func<string, string> Number { get; init; } = text => $"\"{text}\" is not a number";

    /// <summary>The message of the <c>boolean</c> issue, given the cell text (<c>"\"maybe\" is not yes or no"</c>).</summary>
    public Func<string, string> Boolean { get; init; } = text => $"\"{text}\" is not yes or no";

    /// <summary>The message of the <c>date</c> issue, given the cell text (<c>"\"31/02/2026\" is not a date this column reads"</c>).</summary>
    public Func<string, string> Date { get; init; } = text => $"\"{text}\" is not a date this column reads";

    /// <summary>The message of the <c>value.unknown</c> issue, given the cell text (<c>"\"Gold\" is not a known value · choose it in Values"</c>).</summary>
    public Func<string, string> ValueUnknown { get; init; } = text => $"\"{text}\" is not a known value · choose it in Values";

    /// <summary>The message of the <c>value.not-found</c> issue, given the cell text (<c>"\"Gold\" is not a known value"</c>).</summary>
    public Func<string, string> ValueNotFound { get; init; } = text => $"\"{text}\" is not a known value";

    /// <summary>The message of the <c>value.skipped</c> issue, given the cell text (<c>"Left out: \"Gold\" is set to skip its rows"</c>).</summary>
    public Func<string, string> ValueSkipped { get; init; } = text => $"Left out: \"{text}\" is set to skip its rows";

    /// <summary>The message of the <c>row.duplicate</c> issue, given the number of the other row (<c>"Same key as row 4"</c>).</summary>
    public Func<string, string> RowDuplicate { get; init; } = number => $"Same key as row {number}";

    /// <summary>The message of the <c>row.exists</c> issue (<c>"Already stored"</c>).</summary>
    public string RowExists { get; init; } = "Already stored";

    /// <summary>The message of the <c>row.failed</c> issue, which the library writes when a callback of yours (the row factory, a property setter, a rule predicate or <c>ValidateRow</c>) threw. It never contains the text of the exception, which goes to <see cref="SpreadsheetImporter.Logger"/> (<c>"The row could not be checked"</c>).</summary>
    public string RowFailed { get; init; } = "The row could not be checked";

    /// <summary>The message of a <c>pattern</c> issue raised because the check timed out (<c>"The format could not be checked in time"</c>).</summary>
    public string PatternTimeout { get; init; } = "The format could not be checked in time";

    /// <summary>The default message of <see cref="SpreadsheetRule.Email"/> (<c>"Not an email address"</c>).</summary>
    public string Email { get; init; } = "Not an email address";

    /// <summary>The default message of <see cref="SpreadsheetRule.Pattern"/> (<c>"Unexpected format"</c>).</summary>
    public string Pattern { get; init; } = "Unexpected format";

    /// <summary>The default message of <see cref="SpreadsheetRule.Min"/>, given the minimum (<c>"Value is below 0"</c>).</summary>
    public Func<string, string> Min { get; init; } = min => $"Value is below {min}";

    /// <summary>The default message of <see cref="SpreadsheetRule.Max"/>, given the maximum (<c>"Value is above 100"</c>).</summary>
    public Func<string, string> Max { get; init; } = max => $"Value is above {max}";

    /// <summary>The default message of <see cref="SpreadsheetRule.Between"/>, given the minimum and the maximum (<c>"Value is not between 0 and 100"</c>).</summary>
    public Func<string, string, string> Between { get; init; } = (min, max) => $"Value is not between {min} and {max}";

    /// <summary>The message of the <c>cell.excel-error</c> issue, given the error (<c>"The file holds the error #N/A"</c>). See <see cref="SpreadsheetExcelErrorPolicy.TreatAsIssue"/>.</summary>
    public Func<string, string> ExcelError { get; init; } = text => $"The file holds the error {text}";

    /// <summary>The message of the <c>cell.formula-uncached</c> issue (<c>"The file has no value for this formula"</c>). See <see cref="SpreadsheetUncachedFormulaPolicy"/>.</summary>
    public string FormulaUncached { get; init; } = "The file has no value for this formula";

    /// <summary>The message of an issue in the language of this set: the text for its <see cref="SpreadsheetRowIssue.Code"/> when the library wrote the message, or <see cref="SpreadsheetRowIssue.Message"/> as it is when you did.</summary>
    /// <param name="issue">The issue of a row.</param>
    /// <returns>The text to show.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="issue"/> is <see langword="null"/>.</exception>
    public string Resolve(SpreadsheetRowIssue issue)
    {
        ArgumentNullException.ThrowIfNull(issue);
        if (issue.Args is not { } args) return issue.Message;
        string Arg(int index) => index < args.Count ? args[index] : "";
        return issue.Code switch
        {
            "required" => Required,
            "number" => Number(Arg(0)),
            "boolean" => Boolean(Arg(0)),
            "date" => Date(Arg(0)),
            "value.unknown" => ValueUnknown(Arg(0)),
            "value.not-found" => ValueNotFound(Arg(0)),
            "value.skipped" => ValueSkipped(Arg(0)),
            "row.duplicate" => RowDuplicate(Arg(0)),
            "row.exists" => RowExists,
            "row.failed" => RowFailed,
            "pattern" => Arg(0) == "timeout" ? PatternTimeout : Pattern,
            "email" => Email,
            "min" => Min(Arg(0)),
            "max" => Max(Arg(0)),
            "between" => Between(Arg(0), Arg(1)),
            "cell.excel-error" => ExcelError(Arg(0)),
            "cell.formula-uncached" => FormulaUncached,
            _ => issue.Message,
        };
    }
}
