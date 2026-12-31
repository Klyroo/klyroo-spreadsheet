namespace Klyroo.Spreadsheet;

/// <summary>
/// The built-in texts of <see cref="KlySpreadsheetImport"/>: button labels, accessible names, empty states, counters, the messages of the issues the
/// importer raises, and what the live region announces. There is one set per locale of Klyroo.UI (<see cref="SpreadsheetLocales"/>), and the component
/// shows the set of its current locale, the one its <c>Messages</c> come from. Change a set with <see cref="KlyrooSpreadsheetOptions.Texts"/> in
/// <c>AddKlyrooSpreadsheet(s =&gt; ...)</c>.
/// </summary>
/// <remarks>
/// A text that contains a number or a name is a function, so a language can choose its own plural forms and word order.
/// Build a variant with a <c>with</c> expression. A new instance holds the English texts. Text you pass to the component
/// (<c>Title</c>, column labels and descriptions, your own rule messages) is never translated, and neither are the messages of the files the
/// reader refuses (<see cref="System.IO.InvalidDataException"/>), which are English.
/// </remarks>
/// <example>
/// <code>
/// builder.Services.AddKlyrooSpreadsheet(s =&gt; s.Texts("fr", t =&gt; t with
/// {
///     ImportRows = n =&gt; n &lt;= 1 ? $"Lancer l'import de {n} ligne" : $"Lancer l'import de {n} lignes",
///     IssueRowExists = "Cette référence existe déjà",
/// }));
/// </code>
/// </example>
public sealed record SpreadsheetTexts
{
    /// <summary>Creates the texts with their English defaults.</summary>
    public SpreadsheetTexts()
    {
    }

    // Wizard
    /// <summary>The heading of the wizard when you set no <c>Title</c> (<c>"Import"</c>).</summary>
    public string Import { get; init; } = "Import";

    /// <summary>The title of the file step in the step bar (<c>"File"</c>).</summary>
    public string StepFile { get; init; } = "File";

    /// <summary>The title of the columns step (<c>"Columns"</c>).</summary>
    public string StepColumns { get; init; } = "Columns";

    /// <summary>The title of the values step (<c>"Values"</c>).</summary>
    public string StepValues { get; init; } = "Values";

    /// <summary>The title of the review step (<c>"Review"</c>).</summary>
    public string StepReview { get; init; } = "Review";

    /// <summary>The title of the last step (<c>"Import"</c>).</summary>
    public string StepSubmit { get; init; } = "Import";

    /// <summary>The note on a step that was passed over because it had nothing to resolve (<c>"(nothing to do)"</c>).</summary>
    public string NothingToDo { get; init; } = "(nothing to do)";

    /// <summary>The Back button (<c>"Back"</c>).</summary>
    public string Back { get; init; } = "Back";

    /// <summary>The Continue button (<c>"Continue"</c>).</summary>
    public string Continue { get; init; } = "Continue";

    /// <summary>The button that cancels a running import or check (<c>"Cancel"</c>).</summary>
    public string Cancel { get; init; } = "Cancel";

    /// <summary>The button that sends the rest again after a failed import (<c>"Try again"</c>).</summary>
    public string TryAgain { get; init; } = "Try again";

    /// <summary>The button that continues a cancelled import (<c>"Resume the import"</c>).</summary>
    public string ResumeImport { get; init; } = "Resume the import";

    /// <summary>The button shown once the import is done (<c>"Import another file"</c>).</summary>
    public string ImportAnotherFile { get; init; } = "Import another file";

    /// <summary>The import button, given the number of rows it sends (<c>"Import 120 rows"</c>).</summary>
    public Func<int, string> ImportRows { get; init; } = n => $"Import {SpreadsheetLocales.Grouped(n, ",")} rows";

    /// <summary>The hint next to the disabled Continue button of the file step (<c>"Choose a file to continue"</c>).</summary>
    public string ChooseFileToContinue { get; init; } = "Choose a file to continue";

    /// <summary>The hint of the columns step, given the number of required columns without a file column (<c>"Required columns missing: 2"</c>).</summary>
    public Func<int, string> RequiredColumnsMissing { get; init; } = n => $"Required columns missing: {n}";

    /// <summary>The hint of the values step, given the number of open questions (<c>"Values to choose: 3"</c>).</summary>
    public Func<int, string> ValuesToChoose { get; init; } = n => $"Values to choose: {n}";

    /// <summary>The hint of the review step, given the number of invalid rows (<c>"Rows with errors are left out: 4"</c>).</summary>
    public Func<int, string> RowsWithErrorsLeftOut { get; init; } = n => $"Rows with errors are left out: {SpreadsheetLocales.Grouped(n, ",")}";


    // File step
    /// <summary>The text of the drop zone (<c>"Drop your file here or click to choose one"</c>).</summary>
    public string DropFileHere { get; init; } = "Drop your file here or click to choose one";

    /// <summary>The text of the drop zone while a file is read (<c>"Reading the file…"</c>).</summary>
    public string ReadingFile { get; init; } = "Reading the file…";

    /// <summary>The accessible name of the file input (<c>"Choose a file to import"</c>).</summary>
    public string ChooseFileLabel { get; init; } = "Choose a file to import";

    /// <summary>The row limit shown under the drop zone, given the limit (<c>"up to 10,000 rows"</c>).</summary>
    public Func<int, string> UpToRows { get; init; } = n => $"up to {SpreadsheetLocales.Grouped(n, ",")} rows";

    /// <summary>The error for a file over <c>MaxFileSize</c>, given the limit in megabytes, when it is a whole number of them (<c>"The file is larger than 10 MB."</c>).</summary>
    public Func<int, string> FileTooLarge { get; init; } = n => $"The file is larger than {n} MB.";

    /// <summary>The error for a file over <c>MaxFileSize</c>, given the limit in kilobytes, when it is not a whole number of megabytes (<c>"The file is larger than 500 KB."</c>).</summary>
    public Func<int, string> FileTooLargeKilobytes { get; init; } = n => $"The file is larger than {SpreadsheetLocales.Grouped(n, ",")} KB.";

    /// <summary>The heading of the paste area (<c>"Or paste rows copied from a spreadsheet"</c>).</summary>
    public string PasteSummary { get; init; } = "Or paste rows copied from a spreadsheet";

    /// <summary>The accessible name of the paste box (<c>"Rows to import"</c>).</summary>
    public string PasteLabel { get; init; } = "Rows to import";

    /// <summary>The placeholder of the paste box (<c>"Paste the rows here, header row first"</c>).</summary>
    public string PastePlaceholder { get; init; } = "Paste the rows here, header row first";

    /// <summary>The button that loads the pasted rows (<c>"Use these rows"</c>).</summary>
    public string UseTheseRows { get; init; } = "Use these rows";

    /// <summary>The label above the columns the schema expects (<c>"Expected columns:"</c>).</summary>
    public string ExpectedColumns { get; init; } = "Expected columns:";

    /// <summary>The mark of an optional expected column (<c>"optional"</c>).</summary>
    public string Optional { get; init; } = "optional";

    /// <summary>The button that downloads the CSV template (<c>"Download a template"</c>).</summary>
    public string DownloadTemplate { get; init; } = "Download a template";

    /// <summary>The summary of the loaded file, given the number of rows, the number of sheets and the row number of the header (<c>"120 rows · 2 sheets · Column names on row 1"</c>).</summary>
    public Func<int, int, int, string> FileSummary { get; init; } = (rows, sheets, headerRow) => $"{SpreadsheetLocales.Grouped(rows, ",")} {(rows == 1 ? "row" : "rows")} · {sheets} {(sheets == 1 ? "sheet" : "sheets")} · Column names on row {headerRow}";

    /// <summary>The button that unloads the file to choose another (<c>"Replace"</c>).</summary>
    public string Replace { get; init; } = "Replace";

    /// <summary>The label of the sheet list (<c>"Sheet"</c>).</summary>
    public string Sheet { get; init; } = "Sheet";

    /// <summary>The label of the header row list (<c>"Column names on row"</c>).</summary>
    public string ColumnNamesOnRow { get; init; } = "Column names on row";

    /// <summary>The note shown when <see cref="Klyroo.Spreadsheet.SpreadsheetImporter.SavedMapping"/> was applied (<c>"Your saved column mapping was applied."</c>).</summary>
    public string SavedMappingApplied { get; init; } = "Your saved column mapping was applied.";

    /// <summary>The note shown when rows are past the row limit, given the limit and the number of rows left out (<c>"Only the first 10,000 rows are imported. Rows left out because of the limit: 2,345."</c>).</summary>
    public Func<int, int, string> RowLimitNotice { get; init; } = (limit, left) => $"Only the first {SpreadsheetLocales.Grouped(limit, ",")} rows are imported. Rows left out because of the limit: {SpreadsheetLocales.Grouped(left, ",")}.";

    /// <summary>The note shown when rows of a text file had more cells than the column limit and only the first ones were read, given the limit (<c>"Only the first 16,384 columns of the file are read."</c>).</summary>
    public Func<int, string> ColumnLimitNotice { get; init; } = limit => $"Only the first {SpreadsheetLocales.Grouped(limit, ",")} columns of the file are read.";

    /// <summary>The note shown when a rule was stopped because its matches kept timing out, given the column label and the rule code (<c>"The \"pattern\" check of Code was stopped after repeated timeouts. Its remaining values were not checked."</c>).</summary>
    public Func<string, string, string> RuleDisabledNotice { get; init; } = (column, rule) => $"The \"{rule}\" check of {column} was stopped after repeated timeouts. Its remaining values were not checked.";

    /// <summary>The note shown when a rule was stopped because its predicate kept throwing, given the column label and the rule code (<c>"The \"min\" check of Qty was stopped after repeated failures. Its remaining values were not checked."</c>).</summary>
    public Func<string, string, string> RuleFailedNotice { get; init; } = (column, rule) => $"The \"{rule}\" check of {column} was stopped after repeated failures. Its remaining values were not checked.";


    // Columns step
    /// <summary>The button that accepts a suggested file column (<c>"Use it"</c>).</summary>
    public string UseSuggestion { get; init; } = "Use it";

    /// <summary>The suggestion, given the header and the sample values (<c>"\"Code\" has values like A-1, B-2"</c>).</summary>
    public Func<string, string, string> SuggestionText { get; init; } = (header, samples) => $"\"{header}\" has values like {samples}";

    /// <summary>The sample values of a mapped column, given the list (<c>"Samples: A-1, B-2"</c>).</summary>
    public Func<string, string> SamplesText { get; init; } = samples => $"Samples: {samples}";

    /// <summary>The accessible name of the file column list, given the field label (<c>"Column for Email"</c>).</summary>
    public Func<string, string> ColumnFor { get; init; } = label => $"Column for {label}";

    /// <summary>The choice that declares a field absent from the file (<c>"Not in the file"</c>).</summary>
    public string NotInFile { get; init; } = "Not in the file";

    /// <summary>The button that undoes a manual choice or an edit (<c>"Undo"</c>).</summary>
    public string Undo { get; init; } = "Undo";

    /// <summary>The list of file columns no field uses, given the list (<c>"Not imported: Notes, Id"</c>).</summary>
    public Func<string, string> NotImported { get; init; } = list => $"Not imported: {list}";


    // Values step
    /// <summary>The text shown when no value is unknown (<c>"Every value was found in the list"</c>).</summary>
    public string AllValuesFound { get; init; } = "Every value was found in the list";

    /// <summary>The number of rows that hold an unknown value, given the count (<c>"3 rows"</c>).</summary>
    public Func<int, string> RowCount { get; init; } = n => n == 1 ? "1 row" : $"{SpreadsheetLocales.Grouped(n, ",")} rows";

    /// <summary>The accessible name of the answer list, given the value (<c>"Answer for Gold"</c>).</summary>
    public Func<string, string> AnswerFor { get; init; } = value => $"Answer for {value}";

    /// <summary>The first choice of an unanswered question (<c>"Choose…"</c>).</summary>
    public string Choose { get; init; } = "Choose…";

    /// <summary>The choice that creates the value, given the value (<c>"Create \"Gold\""</c>).</summary>
    public Func<string, string> CreateValue { get; init; } = value => $"Create \"{value}\"";

    /// <summary>The choice that imports the rows with an empty cell (<c>"Leave empty"</c>).</summary>
    public string LeaveEmpty { get; init; } = "Leave empty";

    /// <summary>The choice that leaves out the rows that hold the value (<c>"Don't import these rows"</c>).</summary>
    public string SkipRows { get; init; } = "Don't import these rows";


    // Review step
    /// <summary>The label of the statistic that counts the rows to import (<c>"rows to import"</c>).</summary>
    public string RowsToImport { get; init; } = "rows to import";

    /// <summary>The label of the statistic that counts the rows with errors (<c>"rows with errors"</c>).</summary>
    public string RowsWithErrors { get; init; } = "rows with errors";

    /// <summary>The label of the statistic that counts the rows left out (<c>"rows left out"</c>).</summary>
    public string RowsLeftOut { get; init; } = "rows left out";

    /// <summary>The tab of all rows, given their count (<c>"All (120)"</c>).</summary>
    public Func<int, string> TabAll { get; init; } = n => $"All ({SpreadsheetLocales.Grouped(n, ",")})";

    /// <summary>The tab of the rows to import, given their count (<c>"To import (118)"</c>).</summary>
    public Func<int, string> TabImportable { get; init; } = n => $"To import ({SpreadsheetLocales.Grouped(n, ",")})";

    /// <summary>The tab of the invalid rows, given their count (<c>"Invalid (2)"</c>).</summary>
    public Func<int, string> TabInvalid { get; init; } = n => $"Invalid ({SpreadsheetLocales.Grouped(n, ",")})";

    /// <summary>The tab of the rows left out, given their count (<c>"Left out (0)"</c>).</summary>
    public Func<int, string> TabDiscarded { get; init; } = n => $"Left out ({SpreadsheetLocales.Grouped(n, ",")})";

    /// <summary>The accessible name of the group of buttons that filter the review rows: all, to import, with errors, left out (<c>"Rows to show"</c>).</summary>
    public string ReviewFilters { get; init; } = "Rows to show";

    /// <summary>The accessible name of the review table in the grid keyboard mode (<see cref="KlySpreadsheetImport.KeyboardNavigation"/>) (<c>"Rows of the file"</c>).</summary>
    public string ReviewGrid { get; init; } = "Rows of the file";

    /// <summary>The description of the review table in the grid keyboard mode, read by screen readers when the focus enters it: the keys that move and edit (<c>"Arrow keys move between cells. Enter or F2 edits a cell, and typing replaces its value. Page Up and Page Down change the page."</c>).</summary>
    public string ReviewGridKeys { get; init; } = "Arrow keys move between cells. Enter or F2 edits a cell, and typing replaces its value. Page Up and Page Down change the page.";

    /// <summary>The accessible name of the severity filter (<c>"Severity"</c>).</summary>
    public string Severity { get; init; } = "Severity";

    /// <summary>The choice of the severity filter that shows every row (<c>"All severities"</c>).</summary>
    public string AllSeverities { get; init; } = "All severities";

    /// <summary>The choice of the severity filter that shows rows with errors (<c>"Errors"</c>).</summary>
    public string Errors { get; init; } = "Errors";

    /// <summary>The choice of the severity filter that shows rows with warnings (<c>"Warnings"</c>).</summary>
    public string Warnings { get; init; } = "Warnings";

    /// <summary>The accessible name of the issue filter (<c>"Issue"</c>).</summary>
    public string Issue { get; init; } = "Issue";

    /// <summary>The choice of the issue filter that shows every row (<c>"All issues"</c>).</summary>
    public string AllIssues { get; init; } = "All issues";

    /// <summary>The accessible name of the search box (<c>"Search rows"</c>).</summary>
    public string SearchRows { get; init; } = "Search rows";

    /// <summary>The placeholder of the search box (<c>"Search rows…"</c>).</summary>
    public string SearchPlaceholder { get; init; } = "Search rows…";

    /// <summary>The button that shows and hides the find and replace of the review, when <see cref="KlySpreadsheetImport.FindAndReplace"/> is set (<c>"Find and replace"</c>).</summary>
    public string FindAndReplace { get; init; } = "Find and replace";

    /// <summary>The heading and accessible name of the find and replace panel (<c>"Replace a value in a column"</c>).</summary>
    public string ReplaceTitle { get; init; } = "Replace a value in a column";

    /// <summary>The label of the column list of the find and replace (<c>"Column"</c>).</summary>
    public string ReplaceColumn { get; init; } = "Column";

    /// <summary>The label of the text to find (<c>"Find"</c>).</summary>
    public string ReplaceFind { get; init; } = "Find";

    /// <summary>The label of the replacement text (<c>"Replace with"</c>).</summary>
    public string ReplaceWith { get; init; } = "Replace with";

    /// <summary>The label of the check box that matches the whole cell instead of a part of it (<c>"Match the whole cell"</c>).</summary>
    public string ReplaceWholeCell { get; init; } = "Match the whole cell";

    /// <summary>The preview of the find and replace: how many cells would change, given that number (<c>"3 cells to change"</c>, <c>"No cell to change"</c>).</summary>
    public Func<int, string> ReplaceMatches { get; init; } = n => n switch
    {
        0 => "No cell to change",
        1 => "1 cell to change",
        _ => $"{SpreadsheetLocales.Grouped(n, ",")} cells to change",
    };

    /// <summary>The button that replaces the value in every matching cell of the column (<c>"Replace all"</c>).</summary>
    public string ReplaceAll { get; init; } = "Replace all";

    /// <summary>What the panel shows and the live region announces after a replacement, given the number of cells changed (<c>"3 cells replaced"</c>).</summary>
    public Func<int, string> CellsReplaced { get; init; } = n => n switch
    {
        0 => "No cell replaced",
        1 => "1 cell replaced",
        _ => $"{SpreadsheetLocales.Grouped(n, ",")} cells replaced",
    };

    /// <summary>The note under the find and replace: letter case and undo (<c>"Letter case is ignored. Each changed cell can be undone in the row inspector."</c>).</summary>
    public string ReplaceHint { get; init; } = "Letter case is ignored. Each changed cell can be undone in the row inspector.";

    /// <summary>The button that closes the find and replace (<c>"Close"</c>).</summary>
    public string CloseReplace { get; init; } = "Close";

    /// <summary>The size of the selection, given the number of rows (<c>"3 selected"</c>).</summary>
    public Func<int, string> SelectedCount { get; init; } = n => $"{SpreadsheetLocales.Grouped(n, ",")} selected";

    /// <summary>The button that leaves the selected rows out (<c>"Leave out"</c>).</summary>
    public string LeaveOut { get; init; } = "Leave out";

    /// <summary>The button that brings the selected rows back (<c>"Restore"</c>).</summary>
    public string Restore { get; init; } = "Restore";

    /// <summary>The button that empties the selection (<c>"Clear selection"</c>).</summary>
    public string ClearSelection { get; init; } = "Clear selection";

    /// <summary>The accessible name of the checkbox that selects the rows of the page (<c>"Select the rows of this page"</c>).</summary>
    public string SelectPageRows { get; init; } = "Select the rows of this page";

    /// <summary>The heading of the row number column (<c>"Row"</c>).</summary>
    public string ColumnRow { get; init; } = "Row";

    /// <summary>The heading of the status column (<c>"Status"</c>).</summary>
    public string ColumnStatus { get; init; } = "Status";

    /// <summary>The accessible name of a row checkbox, given the row number (<c>"Select row 12"</c>).</summary>
    public Func<int, string> SelectRow { get; init; } = n => $"Select row {n}";

    /// <summary>The accessible name of the button that opens a row, given the row number (<c>"Inspect row 12"</c>).</summary>
    public Func<int, string> InspectRow { get; init; } = n => $"Inspect row {n}";

    /// <summary>The text of a cell with no value (<c>"empty"</c>).</summary>
    public string EmptyCell { get; init; } = "empty";

    /// <summary>The accessible name of the cell editor, given the field label (<c>"Edit Email"</c>).</summary>
    public Func<string, string> EditCell { get; init; } = label => $"Edit {label}";

    /// <summary>The tooltip of an edited cell, given the text in the file (<c>"Original: ada@exmaple.com"</c>).</summary>
    public Func<string, string> OriginalValue { get; init; } = text => $"Original: {text}";

    /// <summary>The status of a row without issues (<c>"Valid"</c>).</summary>
    public string StatusValid { get; init; } = "Valid";

    /// <summary>The status of a row with warnings only (<c>"Warning"</c>).</summary>
    public string StatusWarning { get; init; } = "Warning";

    /// <summary>The status of a row with errors (<c>"Blocking"</c>).</summary>
    public string StatusBlocking { get; init; } = "Blocking";

    /// <summary>The status of a row left out of the import (<c>"Discarded"</c>).</summary>
    public string StatusDiscarded { get; init; } = "Discarded";

    /// <summary>The status of a row the host accepted. It is final: the row can no longer be edited or left out (<c>"Imported"</c>).</summary>
    public string StatusImported { get; init; } = "Imported";

    /// <summary>The text of a review table with no row to show (<c>"No rows to show"</c>).</summary>
    public string NoRows { get; init; } = "No rows to show";

    /// <summary>The button that downloads the invalid rows, given their count (<c>"Download the 2 invalid rows"</c>).</summary>
    public Func<int, string> DownloadInvalidRows { get; init; } = n => n == 1 ? "Download the invalid row" : $"Download the {SpreadsheetLocales.Grouped(n, ",")} invalid rows";

    /// <summary>The error shown when the browser download fails (<c>"The file could not be downloaded"</c>). It never carries the text of the exception.</summary>
    public string DownloadFailed { get; init; } = "The file could not be downloaded";

    /// <summary>The error shown when the file the user chose could not be read from the browser (<c>"The file could not be read"</c>). A file that is not a valid workbook has its own message, written by the library.</summary>
    public string FileReadFailed { get; init; } = "The file could not be read";

    /// <summary>The heading of the last column of the invalid rows download (<c>"Issues"</c>).</summary>
    public string IssuesColumn { get; init; } = "Issues";


    // Pager
    /// <summary>The name of the pager of the review (<c>"Pagination"</c>), which the title of the wizard follows in its accessible name (<c>"Pagination Import people"</c>).</summary>
    public string Pagination { get; init; } = "Pagination";

    /// <summary>The accessible name of the first page button (<c>"First page"</c>).</summary>
    public string FirstPage { get; init; } = "First page";

    /// <summary>The accessible name of the previous page button (<c>"Previous page"</c>).</summary>
    public string PreviousPage { get; init; } = "Previous page";

    /// <summary>The accessible name of the next page button (<c>"Next page"</c>).</summary>
    public string NextPage { get; init; } = "Next page";

    /// <summary>The accessible name of the last page button (<c>"Last page"</c>).</summary>
    public string LastPage { get; init; } = "Last page";

    /// <summary>The page position, given the 1-based page and the page count (<c>"Page 2 of 3"</c>).</summary>
    public Func<int, int, string> PageOf { get; init; } = (page, count) => $"Page {SpreadsheetLocales.Grouped(page, ",")} of {SpreadsheetLocales.Grouped(count, ",")}";

    /// <summary>The rows on the page, given the first row, the last row and the total (<c>"Rows 51 to 100 of 120"</c>).</summary>
    public Func<int, int, int, string> RowsRange { get; init; } = (from, to, total) => $"Rows {SpreadsheetLocales.Grouped(from, ",")} to {SpreadsheetLocales.Grouped(to, ",")} of {SpreadsheetLocales.Grouped(total, ",")}";

    /// <summary>The label of the page size list (<c>"Rows per page"</c>).</summary>
    public string RowsPerPage { get; init; } = "Rows per page";


    // Row inspector
    /// <summary>The title of the inspector, given the row number (<c>"Row 12"</c>).</summary>
    public Func<int, string> InspectorRow { get; init; } = n => $"Row {n}";

    /// <summary>The accessible name of the button that goes to the previous row with issues (<c>"Previous row with issues"</c>).</summary>
    public string PreviousIssueRow { get; init; } = "Previous row with issues";

    /// <summary>The accessible name of the button that goes to the next row with issues (<c>"Next row with issues"</c>).</summary>
    public string NextIssueRow { get; init; } = "Next row with issues";

    /// <summary>The accessible name of the button that closes the inspector (<c>"Close inspector"</c>).</summary>
    public string CloseInspector { get; init; } = "Close inspector";

    /// <summary>The label of an issue that belongs to the whole row (<c>"Row"</c>).</summary>
    public string WholeRow { get; init; } = "Row";

    /// <summary>The button that brings the inspected row back (<c>"Restore this row"</c>).</summary>
    public string RestoreRow { get; init; } = "Restore this row";

    /// <summary>The button that leaves the inspected row out (<c>"Leave out this row"</c>).</summary>
    public string LeaveOutRow { get; init; } = "Leave out this row";


    // Import step
    /// <summary>The summary label of the rows to import (<c>"Rows to import"</c>).</summary>
    public string SummaryToImport { get; init; } = "Rows to import";

    /// <summary>The summary label of the invalid rows (<c>"Invalid, not imported"</c>).</summary>
    public string SummaryInvalid { get; init; } = "Invalid, not imported";

    /// <summary>The summary label of the rows left out (<c>"Left out"</c>).</summary>
    public string SummaryLeftOut { get; init; } = "Left out";

    /// <summary>The summary label of the rows with an edited cell (<c>"Cells edited"</c>).</summary>
    public string SummaryEdited { get; init; } = "Cells edited";

    /// <summary>The progress label of a running import (<c>"Importing…"</c>).</summary>
    public string Importing { get; init; } = "Importing…";

    /// <summary>The progress label of a finished import, given the number of rows accepted (<c>"120 rows imported"</c>).</summary>
    public Func<int, string> RowsImported { get; init; } = n => n == 1 ? "1 row imported" : $"{SpreadsheetLocales.Grouped(n, ",")} rows imported";

    /// <summary>The progress label of a cancelled import (<c>"The import was cancelled"</c>).</summary>
    public string ImportCancelled { get; init; } = "The import was cancelled";

    /// <summary>The progress label of a failed import (<c>"The import failed"</c>).</summary>
    public string ImportFailed { get; init; } = "The import failed";

    /// <summary>The progress count, given the rows sent and the rows to send (<c>"40 of 120"</c>).</summary>
    public Func<int, int, string> Progress { get; init; } = (done, total) => $"{SpreadsheetLocales.Grouped(done, ",")} of {SpreadsheetLocales.Grouped(total, ",")}";

    /// <summary>The note of a failed or cancelled import, given the number of rows already accepted (<c>"40 rows are already imported and will not be sent again."</c>).</summary>
    public Func<int, string> AlreadyImported { get; init; } = n => n == 1 ? "1 row is already imported and will not be sent again." : $"{SpreadsheetLocales.Grouped(n, ",")} rows are already imported and will not be sent again.";
    /// <summary>Under a failed or cancelled import whose saved rows were removed again by the schema's rollback callback.</summary>
    public string ImportRolledBack { get; init; } = "The rows already saved were removed again. The next try sends every row.";
    /// <summary>Under a failed or cancelled import whose rollback callback failed: the saved rows stay imported.</summary>
    public string RollbackFailed { get; init; } = "The rows already saved could not be removed.";

    /// <summary>The count of rows the server refused, given the count (<c>"Rows refused: 2"</c>).</summary>
    public Func<int, string> RowsRefused { get; init; } = n => $"Rows refused: {SpreadsheetLocales.Grouped(n, ",")}";

    /// <summary>The button that sends the refused rows again (<c>"Send them again"</c>).</summary>
    public string SendAgain { get; init; } = "Send them again";

    /// <summary>The button that shows the refused rows (<c>"See them"</c>).</summary>
    public string SeeThem { get; init; } = "See them";


    // Checks that call your server
    /// <summary>The state of the checks while they run (<c>"Checking the rows…"</c>).</summary>
    public string CheckingRows { get; init; } = "Checking the rows…";

    /// <summary>The state of the checks once they finished (<c>"The rows were checked"</c>).</summary>
    public string RowsChecked { get; init; } = "The rows were checked";

    /// <summary>The state of the checks after a cancellation (<c>"The check was cancelled"</c>).</summary>
    public string CheckCancelled { get; init; } = "The check was cancelled";

    /// <summary>The state of the checks after a failure whose text is meant for the user (<see cref="Klyroo.Spreadsheet.SpreadsheetUserMessageException"/>), given that text (<c>"The check failed: ..."</c>).</summary>
    public Func<string, string> CheckFailed { get; init; } = message => $"The check failed: {message}";

    /// <summary>The state of the checks after any other failure (<c>"The check failed"</c>); the exception goes to <see cref="Klyroo.Spreadsheet.SpreadsheetImporter.Logger"/>.</summary>
    public string CheckFailedGeneric { get; init; } = "The check failed";

    /// <summary>The button that runs the checks again (<c>"Check again"</c>).</summary>
    public string CheckAgain { get; init; } = "Check again";


    // Live region
    /// <summary>What the polite live region announces on the review step, given the rows to import, the rows with errors and the rows left out (<c>"To import: 118. With errors: 2. Left out: 0."</c>).</summary>
    public Func<int, int, int, string> LiveReview { get; init; } = (importable, invalid, discarded) => $"To import: {SpreadsheetLocales.Grouped(importable, ",")}. With errors: {SpreadsheetLocales.Grouped(invalid, ",")}. Left out: {SpreadsheetLocales.Grouped(discarded, ",")}.";

    /// <summary>What the live region announces while importing, given the rows sent and the rows to send (<c>"Importing: 40 of 120 rows"</c>).</summary>
    public Func<int, int, string> LiveImporting { get; init; } = (done, total) => $"Importing: {SpreadsheetLocales.Grouped(done, ",")} of {SpreadsheetLocales.Grouped(total, ",")} rows";


    // Issue messages
    /// <summary>The messages of the issues the library writes, shared by the two wizards and by apps without one. The <c>Issue...</c> properties below read and change it, one message at a time.</summary>
    public SpreadsheetIssueTexts Issues { get; init; } = SpreadsheetIssueLocales.En;

    /// <summary>The message of the <c>required</c> issue (<c>"Required value is missing"</c>).</summary>
    public string IssueRequired { get => Issues.Required; init => Issues = Issues with { Required = value }; }

    /// <summary>The message of the <c>number</c> issue, given the cell text (<c>"\"abc\" is not a number"</c>).</summary>
    public Func<string, string> IssueNumber { get => Issues.Number; init => Issues = Issues with { Number = value }; }

    /// <summary>The message of the <c>boolean</c> issue, given the cell text (<c>"\"maybe\" is not yes or no"</c>).</summary>
    public Func<string, string> IssueBoolean { get => Issues.Boolean; init => Issues = Issues with { Boolean = value }; }

    /// <summary>The message of the <c>date</c> issue, given the cell text (<c>"\"31/02/2026\" is not a date this column reads"</c>).</summary>
    public Func<string, string> IssueDate { get => Issues.Date; init => Issues = Issues with { Date = value }; }

    /// <summary>The message of the <c>value.unknown</c> issue, given the cell text (<c>"\"Gold\" is not a known value · choose it in Values"</c>).</summary>
    public Func<string, string> IssueValueUnknown { get => Issues.ValueUnknown; init => Issues = Issues with { ValueUnknown = value }; }

    /// <summary>The message of the <c>value.not-found</c> issue, given the cell text (<c>"\"Gold\" is not a known value"</c>).</summary>
    public Func<string, string> IssueValueNotFound { get => Issues.ValueNotFound; init => Issues = Issues with { ValueNotFound = value }; }

    /// <summary>The message of the <c>value.skipped</c> issue, given the cell text (<c>"Left out: \"Gold\" is set to skip its rows"</c>).</summary>
    public Func<string, string> IssueValueSkipped { get => Issues.ValueSkipped; init => Issues = Issues with { ValueSkipped = value }; }

    /// <summary>The message of the <c>row.duplicate</c> issue, given the number of the other row (<c>"Same key as row 4"</c>).</summary>
    public Func<string, string> IssueRowDuplicate { get => Issues.RowDuplicate; init => Issues = Issues with { RowDuplicate = value }; }

    /// <summary>The message of the <c>row.exists</c> issue (<c>"Already stored"</c>).</summary>
    public string IssueRowExists { get => Issues.RowExists; init => Issues = Issues with { RowExists = value }; }

    /// <summary>The message of the <c>row.failed</c> issue, which the library writes when a callback of yours (the row factory, a property setter, a rule predicate or <c>ValidateRow</c>) threw. It never contains the text of the exception, which goes to <see cref="Klyroo.Spreadsheet.SpreadsheetImporter.Logger"/> (<c>"The row could not be checked"</c>).</summary>
    public string IssueRowFailed { get => Issues.RowFailed; init => Issues = Issues with { RowFailed = value }; }

    /// <summary>The message of a <c>pattern</c> issue raised because the check timed out (<c>"The format could not be checked in time"</c>).</summary>
    public string IssuePatternTimeout { get => Issues.PatternTimeout; init => Issues = Issues with { PatternTimeout = value }; }

    /// <summary>The default message of <see cref="Klyroo.Spreadsheet.SpreadsheetRule.Email"/> (<c>"Not an email address"</c>).</summary>
    public string IssueEmail { get => Issues.Email; init => Issues = Issues with { Email = value }; }

    /// <summary>The default message of <see cref="Klyroo.Spreadsheet.SpreadsheetRule.Pattern"/> (<c>"Unexpected format"</c>).</summary>
    public string IssuePattern { get => Issues.Pattern; init => Issues = Issues with { Pattern = value }; }

    /// <summary>The default message of <see cref="Klyroo.Spreadsheet.SpreadsheetRule.Min"/>, given the minimum (<c>"Value is below 0"</c>).</summary>
    public Func<string, string> IssueMin { get => Issues.Min; init => Issues = Issues with { Min = value }; }

    /// <summary>The default message of <see cref="Klyroo.Spreadsheet.SpreadsheetRule.Max"/>, given the maximum (<c>"Value is above 100"</c>).</summary>
    public Func<string, string> IssueMax { get => Issues.Max; init => Issues = Issues with { Max = value }; }

    /// <summary>The default message of <see cref="Klyroo.Spreadsheet.SpreadsheetRule.Between"/>, given the minimum and the maximum (<c>"Value is not between 0 and 100"</c>).</summary>
    public Func<string, string, string> IssueBetween { get => Issues.Between; init => Issues = Issues with { Between = value }; }

    /// <summary>The message of the <c>cell.excel-error</c> issue, given the error (<c>"The file holds the error #N/A"</c>). See <see cref="SpreadsheetExcelErrorPolicy.TreatAsIssue"/>.</summary>
    public Func<string, string> IssueExcelError { get => Issues.ExcelError; init => Issues = Issues with { ExcelError = value }; }

    /// <summary>The message of the <c>cell.formula-uncached</c> issue (<c>"The file has no value for this formula"</c>). See <see cref="SpreadsheetUncachedFormulaPolicy"/>.</summary>
    public string IssueFormulaUncached { get => Issues.FormulaUncached; init => Issues = Issues with { FormulaUncached = value }; }

    /// <summary>The message of an issue in the language of this set: the text for its <see cref="SpreadsheetRowIssue.Code"/> when the library wrote the message, or <see cref="SpreadsheetRowIssue.Message"/> as it is when you did.</summary>
    /// <param name="issue">The issue of a row.</param>
    /// <returns>The text to show.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="issue"/> is <see langword="null"/>.</exception>
    public string ResolveIssue(SpreadsheetRowIssue issue) => Issues.Resolve(issue);

    /// <summary>The title of a wizard step in the step bar.</summary>
    /// <param name="stepKey">One of <c>file</c>, <c>columns</c>, <c>values</c>, <c>review</c> or <c>submit</c> (<see cref="SpreadsheetStepStatus.Key"/>).</param>
    /// <param name="fallback">The text to return for another key.</param>
    /// <returns>The title.</returns>
    public string StepTitle(string stepKey, string fallback = "") => stepKey switch
    {
        "file" => StepFile,
        "columns" => StepColumns,
        "values" => StepValues,
        "review" => StepReview,
        "submit" => StepSubmit,
        _ => fallback,
    };

    /// <summary>The text of a row status.</summary>
    /// <param name="status">The status of a row.</param>
    /// <returns>The text.</returns>
    public string StatusText(SpreadsheetRowStatus status) => status switch
    {
        SpreadsheetRowStatus.Valid => StatusValid,
        SpreadsheetRowStatus.Warning => StatusWarning,
        SpreadsheetRowStatus.Blocking => StatusBlocking,
        _ => StatusDiscarded,
    };
}
