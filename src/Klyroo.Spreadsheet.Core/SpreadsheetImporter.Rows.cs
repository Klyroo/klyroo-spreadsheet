using System.Globalization;

namespace Klyroo.Spreadsheet;

// The row pipeline: matching file columns to the schema, parsing every row once, and then keeping the rows up to date one change at a time.
// A full pass (Recompute) runs when the file, the layout or the column mapping changes. Editing a cell, answering a value, leaving rows out
// or applying a server result touches only the rows (and columns) concerned: the duplicate-key index tells which other rows a key change affects.
public abstract partial class SpreadsheetImporter
{
    // A row as parsed from the file text and the user's edits, before the checks that look at other rows (duplicate keys, existing records,
    // limits, manual discards) and before server and async results are added. Immutable once built: an edit replaces it.
    private sealed class ParsedRow
    {
        public required int Index { get; init; }
        public required int RowNumber { get; init; }
        public required object?[] Values { get; init; }
        public required Dictionary<string, SpreadsheetCellView> Cells { get; init; }
        public required List<SpreadsheetRowIssue> CellIssues { get; init; }
        public required IReadOnlyList<SpreadsheetRowIssue>? RowCheckIssues { get; init; }
        public required List<SpreadsheetRowIssue> Issues { get; init; }
        public required bool SkippedByValue { get; init; }
        public required bool Edited { get; init; }
        public required UnknownEntry[] Unknown { get; init; }
        public required string? DuplicateKey { get; init; }

        // The text of the row key, kept once asked for: see RowKeyText.
        public string? KeyText { get; set; }
    }

    // A plain struct, not a record struct: nothing compares, prints or deconstructs these, and a record would add ten members to the assembly for each.
    private readonly struct UnknownEntry(string id, SpreadsheetColumnSchema column, string raw, string normalized)
    {
        public string Id { get; } = id;
        public SpreadsheetColumnSchema Column { get; } = column;
        public string Raw { get; } = raw;
        public string Normalized { get; } = normalized;
    }

    private struct IssueCounter
    {
        public int RowCount;
        public int ErrorCount;
        public int WarningCount;
    }

    private static readonly UnknownEntry[] NoUnknown = [];

    private IReadOnlyList<IReadOnlyList<string>> _dataRows = [];
    private IReadOnlyList<int> _dataRowNumbers = [];
    private Dictionary<(int RowNumber, int ColumnIndex), SpreadsheetCellDiagnostic>? _cellDiagnostics;
    private List<ParsedRow> _parsed = [];
    private SpreadsheetRow[] _rowArr = [];
    private bool _rowArrShared;
    private IReadOnlyList<SpreadsheetFieldState> _missingFields = [];
    private IReadOnlyList<SpreadsheetValueQuestion> _openQuestions = [];
    private readonly Dictionary<string, List<int>> _keyGroups = new(StringComparer.Ordinal);
    private readonly Dictionary<SpreadsheetColumnSchema, Dictionary<string, SpreadsheetOption>> _optionIndexes = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<(string? Field, string Code), IssueCounter> _issueCounts = [];
    private IReadOnlyList<SpreadsheetIssueSummary> _issueSummaryCache = [];
    private bool _issueSummaryDirty;
    private int? _defaultMaxRows;

    // Bumped whenever a row changes (rows version) or a review filter changes (view version): the lists built from the rows are cached against them.
    private int _rowsVersion = 1;
    private int _viewVersion = 1;
    private (int Version, IReadOnlyList<SpreadsheetRow> Rows) _allCache;
    private (int Version, IReadOnlyList<SpreadsheetRow> Rows) _importableCache;
    private (int Version, IReadOnlyList<SpreadsheetRow> Rows) _invalidCache;
    private (int Version, IReadOnlyList<SpreadsheetRow> Rows) _discardedCache;
    private (int Rows, int View, IReadOnlyList<SpreadsheetRow> List) _visibleCache;
    private (int Rows, int View, int Page, int Size, IReadOnlyList<SpreadsheetRow> List) _pageCache;

    private static IReadOnlyList<SpreadsheetRow> Cached(ref (int Version, IReadOnlyList<SpreadsheetRow> Rows) cache, int version, Func<IReadOnlyList<SpreadsheetRow>> build)
    {
        if (cache.Version != version || cache.Rows is null)
        {
            cache = (version, build());
        }
        return cache.Rows;
    }

    private void BumpRows() => _rowsVersion++;

    private void BumpView() => _viewVersion++;

    // Copy-on-write snapshot of _rowArr: avoids copying the full array on every edit when no snapshot was taken,
    // while guaranteeing any previously returned AllRows/VisibleReviewRows list remains an immutable snapshot.
    private IReadOnlyList<SpreadsheetRow> SnapshotAllRows()
    {
        _rowArrShared = true;
        return _rowArr;
    }

    private void EnsureRowArrayWritable()
    {
        if (!_rowArrShared) return;
        _rowArr = _rowArr.AsSpan().ToArray();
        _rowArrShared = false;
    }

    /// <summary>The total number of data rows after the header, computed in O(1).</summary>
    public int RowCount => _rowArr.Length;

    /// <summary>The number of importable rows (equals <c>ImportableRows.Count</c>), maintained incrementally in O(1).</summary>
    public int ImportableCount { get; private set; }

    /// <summary>The number of non-discarded rows with at least one error (equals <c>InvalidRows.Count</c>), maintained incrementally in O(1).</summary>
    public int InvalidCount { get; private set; }

    /// <summary>The number of discarded rows (equals <c>DiscardedRows.Count</c>), maintained incrementally in O(1).</summary>
    public int DiscardedCount { get; private set; }

    /// <summary>The number of rows with at least one edited cell, maintained incrementally in O(1).</summary>
    public int EditedCount { get; private set; }

    /// <summary>Aggregated counts of distinct rows per issue (<see cref="SpreadsheetRowIssue.Field"/> and <see cref="SpreadsheetRowIssue.Code"/>), ordered by descending row count. Maintained incrementally as rows change.</summary>
    public IReadOnlyList<SpreadsheetIssueSummary> IssueSummary
    {
        get
        {
            if (!_issueSummaryDirty) return _issueSummaryCache;
            if (_issueCounts.Count == 0)
            {
                _issueSummaryCache = [];
            }
            else
            {
                var list = new SpreadsheetIssueSummary[_issueCounts.Count];
                var idx = 0;
                foreach (var ((fieldKey, code), counter) in _issueCounts)
                {
                    var level = counter.ErrorCount > 0 ? SpreadsheetIssueLevel.Error
                        : counter.WarningCount > 0 ? SpreadsheetIssueLevel.Warning
                        : SpreadsheetIssueLevel.Info;
                    list[idx++] = new SpreadsheetIssueSummary(fieldKey, code, level, counter.RowCount);
                }
                Array.Sort(list, static (a, b) =>
                {
                    var cmp = b.RowCount.CompareTo(a.RowCount);
                    if (cmp != 0) return cmp;
                    cmp = string.CompareOrdinal(a.Field, b.Field);
                    return cmp != 0 ? cmp : string.CompareOrdinal(a.Code, b.Code);
                });
                _issueSummaryCache = list;
            }
            _issueSummaryDirty = false;
            return _issueSummaryCache;
        }
    }

    private void ResetSummaryCounters()
    {
        ImportableCount = 0;
        InvalidCount = 0;
        DiscardedCount = 0;
        EditedCount = 0;
        _issueCounts.Clear();
        _issueSummaryCache = [];
        _issueSummaryDirty = false;
    }

    private void SetRow(int index, SpreadsheetRow next)
    {
        var previous = _rowArr[index];
        _rowArr[index] = next;
        UpdateSummaryCounters(previous, next);
    }

    private void AddRowSummary(SpreadsheetRow row)
    {
        if (row.Importable) ImportableCount++;
        if (row.DiscardReason is null && row.Status == SpreadsheetRowStatus.Blocking) InvalidCount++;
        if (row.DiscardReason is not null) DiscardedCount++;
        if (row.Edited) EditedCount++;
        if (row.Issues.Count > 0) ApplyRowIssues(row.Issues, +1);
    }

    private void UpdateSummaryCounters(SpreadsheetRow? previous, SpreadsheetRow next)
    {
        if (previous is not null)
        {
            if (previous.Importable) ImportableCount--;
            if (previous.DiscardReason is null && previous.Status == SpreadsheetRowStatus.Blocking) InvalidCount--;
            if (previous.DiscardReason is not null) DiscardedCount--;
            if (previous.Edited) EditedCount--;
            if (previous.Issues.Count > 0) ApplyRowIssues(previous.Issues, -1);
        }
        AddRowSummary(next);
    }

    private void ApplyRowIssues(IReadOnlyList<SpreadsheetRowIssue> issues, int delta)
    {
        var count = issues.Count;
        for (var i = 0; i < count; i++)
        {
            var issue = issues[i];
            // Deduplicate distinct (Field, Code) pairs within one row without allocating a HashSet.
            var duplicate = false;
            for (var prev = 0; prev < i; prev++)
            {
                if (issues[prev].Code == issue.Code && issues[prev].Field == issue.Field)
                {
                    duplicate = true;
                    break;
                }
            }
            if (duplicate) continue;

            // Compute highest severity for this (Field, Code) within the row.
            var maxLevel = issue.Level;
            for (var next = i + 1; next < count; next++)
            {
                if (issues[next].Code == issue.Code && issues[next].Field == issue.Field && issues[next].Level > maxLevel)
                {
                    maxLevel = issues[next].Level;
                }
            }

            var key = (issue.Field, issue.Code);
            _issueCounts.TryGetValue(key, out var entry);
            entry.RowCount += delta;
            if (maxLevel == SpreadsheetIssueLevel.Error) entry.ErrorCount += delta;
            else if (maxLevel == SpreadsheetIssueLevel.Warning) entry.WarningCount += delta;

            if (entry.RowCount <= 0) _issueCounts.Remove(key);
            else _issueCounts[key] = entry;
            _issueSummaryDirty = true;
        }
    }

    /// <summary>Every data row after the header, discarded ones included. The list is a snapshot: it does not change when you edit afterwards, and it is rebuilt on the next access after a change.</summary>
    public IReadOnlyList<SpreadsheetRow> AllRows => Cached(ref _allCache, _rowsVersion, SnapshotAllRows);

    /// <summary>The rows that would be sent on submit. The list is cached until a row changes.</summary>
    public IReadOnlyList<SpreadsheetRow> ImportableRows => Cached(ref _importableCache, _rowsVersion, BuildImportableRows);

    /// <summary>The rows with at least one error that are not discarded. The list is cached until a row changes.</summary>
    public IReadOnlyList<SpreadsheetRow> InvalidRows => Cached(ref _invalidCache, _rowsVersion, BuildInvalidRows);

    /// <summary>The rows left out of the import for any reason. The list is cached until a row changes.</summary>
    public IReadOnlyList<SpreadsheetRow> DiscardedRows => Cached(ref _discardedCache, _rowsVersion, BuildDiscardedRows);

    private IReadOnlyList<SpreadsheetRow> BuildImportableRows()
    {
        var count = ImportableCount;
        if (count == 0) return [];
        if (count == _rowArr.Length) return SnapshotAllRows();
        var result = new SpreadsheetRow[count];
        var at = 0;
        foreach (var row in _rowArr)
        {
            if (row.Importable) result[at++] = row;
        }
        return result;
    }

    private IReadOnlyList<SpreadsheetRow> BuildInvalidRows()
    {
        var count = InvalidCount;
        if (count == 0) return [];
        var result = new SpreadsheetRow[count];
        var at = 0;
        foreach (var row in _rowArr)
        {
            if (row.DiscardReason is null && row.Status == SpreadsheetRowStatus.Blocking) result[at++] = row;
        }
        return result;
    }

    private IReadOnlyList<SpreadsheetRow> BuildDiscardedRows()
    {
        var count = DiscardedCount;
        if (count == 0) return [];
        if (count == _rowArr.Length) return SnapshotAllRows();
        var result = new SpreadsheetRow[count];
        var at = 0;
        foreach (var row in _rowArr)
        {
            if (row.DiscardReason is not null) result[at++] = row;
        }
        return result;
    }

    /// <summary>The fields with status <see cref="SpreadsheetColumnStatus.Missing"/>. Submission is blocked while this is not empty.</summary>
    public IReadOnlyList<SpreadsheetFieldState> MissingFields => _missingFields;

    /// <summary>The questions with no answer yet. Submission is blocked while this is not empty.</summary>
    public IReadOnlyList<SpreadsheetValueQuestion> OpenQuestions => _openQuestions;

    /// <summary>
    /// A row limit that applies when <see cref="SpreadsheetSchema.MaxRows"/> is <see langword="null"/>. <see langword="null"/> (the default) means no limit.
    /// <c>KlySpreadsheetImport</c> sets it from its <c>MaxRows</c> parameter. Rows past the limit are left out with <see cref="SpreadsheetDiscardReason.Limit"/>.
    /// </summary>
    public int? DefaultMaxRows
    {
        get => _defaultMaxRows;
        set
        {
            if (_defaultMaxRows == value) return;
            _defaultMaxRows = value;
            if (!FileLoaded) return;
            MarkAsyncDirty();                 // rows the new limit takes in were never checked
            RefinalizeAll();
            Changed?.Invoke();
        }
    }

    /// <summary>The row limit in force: <see cref="SpreadsheetSchema.MaxRows"/> when set, otherwise <see cref="DefaultMaxRows"/>. <see langword="null"/> when there is no limit.</summary>
    public int? EffectiveMaxRows => Schema.MaxRows ?? _defaultMaxRows;

    /// <summary>The number of rows left out because they are past <see cref="EffectiveMaxRows"/>.</summary>
    public int LimitedRowCount => EffectiveMaxRows is { } max ? Math.Max(0, _rowArr.Length - Math.Max(0, max)) : 0;

    // Parsing

    // Match timeouts counted per rule (column key and position in Rules) during the current read, and the rules stopped after too many.
    private readonly Dictionary<(string Column, int Rule), int> _ruleTimeouts = [];
    private readonly List<SpreadsheetDisabledRule> _disabledRules = [];

    /// <summary>The rules the importer stopped evaluating in the current read because their matches kept timing out (see <see cref="SpreadsheetSchema.RuleTimeoutLimit"/>). Values after the rule was stopped were not checked by it. Empty in the normal case.</summary>
    public IReadOnlyList<SpreadsheetDisabledRule> DisabledRules => _disabledRules;

    // What the host's callbacks threw during the current pass (a read or an edit), by source, so the log gets one entry per rule with a count.
    private sealed class HostFailure(string source, Exception first)
    {
        public string Source { get; } = source;
        public Exception First { get; } = first;
        public int Count { get; set; }
        public bool Stopped { get; set; }
    }

    private readonly Dictionary<string, HostFailure> _passFailures = [];
    private readonly HashSet<(string Column, int Rule)> _failedRules = [];

    // The generic text the uploader sees when a callback of the host threw. The component shows the text of the user's locale for the code.
    internal static SpreadsheetRowIssue RowFailedIssue(string? field) =>
        new(field, "row.failed", SpreadsheetIssueLevel.Error, "The row could not be checked", []);

    private void NoteHostFailure(string source, Exception exception, bool stopped = false)
    {
        if (!_passFailures.TryGetValue(source, out var failure))
        {
            failure = new HostFailure(source, exception);
            _passFailures[source] = failure;
        }
        failure.Count++;
        failure.Stopped |= stopped;
    }

    private void FlushHostFailures()
    {
        if (_passFailures.Count == 0) return;
        var logger = Logger;
        foreach (var failure in _passFailures.Values)
        {
            if (logger is not null) SpreadsheetLog.HostCallbackFailed(logger, failure.Source, failure.Count, failure.Stopped, failure.First);
        }
        _passFailures.Clear();
    }

    private void Recompute()
    {
        try
        {
            RecomputeCore();
        }
        finally
        {
            FlushHostFailures();
        }
    }

    private void RecomputeCore()
    {
        _ruleTimeouts.Clear();
        _failedRules.Clear();
        _disabledRules.Clear();
        _asyncChecked.Clear();
        _asyncIssues.Clear();
        MarkAsyncDirty();

        var sheet = CurrentSheet;
        if (sheet is null || sheet.Rows.Count == 0 || _headerRowIndex >= sheet.Rows.Count)
        {
            Headers = [];
            UnusedHeaders = [];
            _fields = Schema.Columns.Select(c => new SpreadsheetFieldState(
                c,
                c.HasDefault ? SpreadsheetColumnStatus.Default : c.Required ? SpreadsheetColumnStatus.Missing : SpreadsheetColumnStatus.Unmatched,
                null, null, null, [], null)).ToList();
            _missingFields = _fields.Where(f => f.Status == SpreadsheetColumnStatus.Missing).ToList();
            _questions = [];
            _openQuestions = [];
            _dataRows = [];
            _dataRowNumbers = [];
            _cellDiagnostics = null;
            _parsed = [];
            _rowArr = [];
            _rowArrShared = false;
            _keyGroups.Clear();
            ResetSummaryCounters();
            BumpRows();
            return;
        }

        if (sheet.CellDiagnostics is { Count: > 0 } diags)
        {
            var map = new Dictionary<(int RowNumber, int ColumnIndex), SpreadsheetCellDiagnostic>(diags.Count);
            foreach (var diag in diags)
            {
                map[(diag.RowNumber, diag.ColumnIndex)] = diag;
            }
            _cellDiagnostics = map;
        }
        else
        {
            _cellDiagnostics = null;
        }

        Headers = sheet.Rows[_headerRowIndex];
        var dataRowSlice = sheet.Rows.Skip(_headerRowIndex + 1).ToList();
        _dataRows = dataRowSlice;
        _dataRowNumbers = sheet.RowNumbers.Skip(_headerRowIndex + 1).ToList();

        // 1. Match columns
        var usedHeaders = new HashSet<int>();
        var matchedIndexByField = new Dictionary<string, (int? Index, string? AssignedBy)>(StringComparer.Ordinal);

        foreach (var col in Schema.Columns.Where(c => string.IsNullOrEmpty(c.From)))
        {
            if (_manualColumns.TryGetValue(col.Key, out var manualIdx))
            {
                if (manualIdx is { } idx && idx >= 0 && idx < Headers.Count)
                {
                    usedHeaders.Add(idx);
                    matchedIndexByField[col.Key] = (idx, "user");
                }
                else
                {
                    matchedIndexByField[col.Key] = (null, null);
                }
            }
        }

        var normalizedHeaders = new string?[Headers.Count];
        foreach (var col in Schema.Columns.Where(c => string.IsNullOrEmpty(c.From)))
        {
            if (matchedIndexByField.ContainsKey(col.Key)) continue;
            int? found = null;
            for (var h = 0; h < Headers.Count; h++)
            {
                if (usedHeaders.Contains(h) || string.IsNullOrWhiteSpace(Headers[h])) continue;
                if (IsHeaderMatch(col, normalizedHeaders[h] ??= NormalizeText(Headers[h])))
                {
                    found = h;
                    usedHeaders.Add(h);
                    break;
                }
            }
            matchedIndexByField[col.Key] = (found, found.HasValue ? "file" : null);
        }

        var unusedHeaderIndices = Enumerable.Range(0, Headers.Count)
            .Where(i => !usedHeaders.Contains(i) && !string.IsNullOrWhiteSpace(Headers[i]))
            .ToList();
        UnusedHeaders = unusedHeaderIndices.Select(i => Headers[i]).ToList();

        // 2. Compute column states + 80% pass rate suggestions for missing columns
        var suggestedHeadersTaken = new HashSet<int>();
        var fieldStates = new List<SpreadsheetFieldState>(Schema.Columns.Count);
        foreach (var col in Schema.Columns)
        {
            int? hIdx = null;
            string? assignedBy = null;
            if (string.IsNullOrEmpty(col.From) && matchedIndexByField.TryGetValue(col.Key, out var m))
            {
                hIdx = m.Index;
                assignedBy = m.AssignedBy;
            }

            var status = hIdx.HasValue ? SpreadsheetColumnStatus.Matched
                : !string.IsNullOrEmpty(col.From) ? SpreadsheetColumnStatus.Matched
                : col.HasDefault ? SpreadsheetColumnStatus.Default
                : col.Required ? SpreadsheetColumnStatus.Missing
                : SpreadsheetColumnStatus.Unmatched;

            var samples = hIdx.HasValue
                ? CollectDistinctSamples(dataRowSlice, hIdx.Value, 3)
                : [];

            SpreadsheetColumnSuggestion? suggestion = null;
            if (status == SpreadsheetColumnStatus.Missing && CanSuggestColumn(col))
            {
                foreach (var candidateIdx in unusedHeaderIndices)
                {
                    if (suggestedHeadersTaken.Contains(candidateIdx)) continue;
                    var sampleCells = CollectNonEmptyCells(dataRowSlice, candidateIdx, SuggestionSampleSize);
                    if (sampleCells.Count < 2) continue;
                    var passCount = sampleCells.Count(cell => PassesColumnCheck(col, cell, InvariantNumbers));
                    if ((double)passCount / sampleCells.Count >= SuggestionPassRate)
                    {
                        suggestedHeadersTaken.Add(candidateIdx);
                        suggestion = new SpreadsheetColumnSuggestion(
                            candidateIdx,
                            Headers[candidateIdx],
                            sampleCells.Distinct(StringComparer.Ordinal).Take(3).ToList());
                        break;
                    }
                }
            }

            fieldStates.Add(new SpreadsheetFieldState(
                col,
                status,
                hIdx,
                hIdx.HasValue ? Headers[hIdx.Value] : null,
                assignedBy,
                samples,
                suggestion));
        }
        _fields = fieldStates;
        _missingFields = fieldStates.Where(f => f.Status == SpreadsheetColumnStatus.Missing).ToList();

        // 3. Parse every row, index the duplicate keys, then finalize the rows
        var parsed = new List<ParsedRow>(dataRowSlice.Count);
        for (var rIdx = 0; rIdx < dataRowSlice.Count; rIdx++)
        {
            parsed.Add(ParseRow(rIdx));
        }
        _parsed = parsed;

        _keyGroups.Clear();
        for (var i = 0; i < parsed.Count; i++)
        {
            if (parsed[i].DuplicateKey is { } key) IndexAdd(key, i);
        }

        ResetSummaryCounters();
        var rows = new SpreadsheetRow[parsed.Count];
        for (var i = 0; i < rows.Length; i++)
        {
            var row = BuildRow(parsed[i]);
            rows[i] = row;
            AddRowSummary(row);
        }
        _rowArr = rows;
        _rowArrShared = false;
        BumpRows();

        // 4. Build value questions
        RebuildQuestions();
    }

    private ParsedRow ParseRow(int rIdx)
    {
        var rawCells = _dataRows[rIdx];
        var rowNumber = _dataRowNumbers[rIdx];
        var rowValues = new object?[_fields.Count];
        var cellViews = new Dictionary<string, SpreadsheetCellView>(_fields.Count, StringComparer.Ordinal);
        var cellIssues = new List<SpreadsheetRowIssue>();
        List<UnknownEntry>? unknown = null;
        var skippedByValue = false;
        var rowEdited = false;

        for (var fieldIndex = 0; fieldIndex < _fields.Count; fieldIndex++)
        {
            ParseCell(rIdx, rowNumber, rawCells, fieldIndex, cellViews, cellIssues, ref unknown,
                out var parsedVal, out var cellSkipped, out var cellEdited);
            rowValues[fieldIndex] = parsedVal;
            if (cellSkipped) skippedByValue = true;
            if (cellEdited) rowEdited = true;
        }

        var rowCheckIssues = Schema.CheckRow(rowValues, out var rowFailure);
        if (rowFailure is not null) NoteHostFailure("the row factory, a property setter or ValidateRow", rowFailure);

        List<SpreadsheetRowIssue> allIssues;
        if (rowCheckIssues is { Count: > 0 })
        {
            allIssues = new List<SpreadsheetRowIssue>(cellIssues.Count + rowCheckIssues.Count);
            allIssues.AddRange(cellIssues);
            allIssues.AddRange(rowCheckIssues);
        }
        else
        {
            allIssues = cellIssues;
        }

        string? duplicateKey = null;
        if (Schema.RowKeyIndex >= 0)
        {
            var key = KeyText(rowValues[Schema.RowKeyIndex]).Trim().ToLowerInvariant();
            if (!string.IsNullOrEmpty(key)) duplicateKey = key;
        }

        return new ParsedRow
        {
            Index = rIdx,
            RowNumber = rowNumber,
            Values = rowValues,
            Cells = cellViews,
            CellIssues = cellIssues,
            RowCheckIssues = rowCheckIssues,
            Issues = allIssues,
            SkippedByValue = skippedByValue,
            Edited = rowEdited,
            Unknown = unknown is null ? NoUnknown : unknown.ToArray(),
            DuplicateKey = duplicateKey,
        };
    }

    private void ParseCell(
        int rIdx,
        int rowNumber,
        IReadOnlyList<string> rawCells,
        int fieldIndex,
        Dictionary<string, SpreadsheetCellView> cellViews,
        List<SpreadsheetRowIssue> rowIssues,
        ref List<UnknownEntry>? unknown,
        out object? parsedVal,
        out bool skippedByValue,
        out bool hasEdit)
    {
        var fState = _fields[fieldIndex];
        var col = fState.Column;
        string originalText;
        if (!string.IsNullOrEmpty(col.From) && cellViews.TryGetValue(col.From, out var fromCell))
        {
            originalText = fromCell.Text;
        }
        else if (fState.HeaderIndex is { } hi && hi < rawCells.Count)
        {
            originalText = rawCells[hi];
        }
        else
        {
            originalText = "";
        }

        hasEdit = _edits.TryGetValue((rIdx, col.Key), out var editedText);
        var cellText = hasEdit ? editedText! : originalText;

        parsedVal = null;
        skippedByValue = false;
        var displayText = cellText;
        var defaulted = false;
        var created = false;
        SpreadsheetRowIssue? fieldIssue = null;

        // Workbook-level cell diagnostics (Excel errors / uncached formulas) apply to the original workbook cell until edited.
        SpreadsheetCellDiagnostic? diagnostic = null;
        if (!hasEdit && string.IsNullOrEmpty(col.From) && fState.HeaderIndex is { } diagColIdx && _cellDiagnostics is not null)
        {
            _cellDiagnostics.TryGetValue((rowNumber, diagColIdx), out diagnostic);
        }

        if (diagnostic is { Kind: SpreadsheetCellDiagnosticKind.ExcelError })
        {
            var rawError = string.IsNullOrEmpty(diagnostic.RawText) ? cellText : diagnostic.RawText;
            fieldIssue = new SpreadsheetRowIssue(col.Key, "cell.excel-error", SpreadsheetIssueLevel.Error, $"The file holds the error {rawError}", [rawError]);
            rowIssues.Add(fieldIssue);
            cellViews[col.Key] = new SpreadsheetCellView(cellText, originalText, displayText, hasEdit, defaulted, created, fieldIssue);
            return;
        }

        if (diagnostic is { Kind: SpreadsheetCellDiagnosticKind.UncachedFormulaError })
        {
            fieldIssue = new SpreadsheetRowIssue(col.Key, "cell.formula-uncached", SpreadsheetIssueLevel.Error, "The file has no value for this formula", []);
            rowIssues.Add(fieldIssue);
            cellViews[col.Key] = new SpreadsheetCellView(cellText, originalText, displayText, hasEdit, defaulted, created, fieldIssue);
            return;
        }

        if (diagnostic is { Kind: SpreadsheetCellDiagnosticKind.UncachedFormulaWarning })
        {
            fieldIssue = new SpreadsheetRowIssue(col.Key, "cell.formula-uncached", SpreadsheetIssueLevel.Warning, "The file has no value for this formula", []);
            rowIssues.Add(fieldIssue);
        }

        if (string.IsNullOrWhiteSpace(cellText))
        {
            if (col.HasDefault)
            {
                parsedVal = col.DefaultBoxed;
                displayText = SpreadsheetValueConverter.DisplayText(col, col.DefaultBoxed);
                defaulted = true;
            }
            else if (col.Required)
            {
                var reqIssue = new SpreadsheetRowIssue(col.Key, "required", SpreadsheetIssueLevel.Error, "Required value is missing", []);
                rowIssues.Add(reqIssue);
                fieldIssue = reqIssue;
            }
        }
        else if (col.Kind == SpreadsheetColumnKind.Select)
        {
            var matchedOpt = MatchSelectOption(col, cellText);
            if (matchedOpt is not null)
            {
                parsedVal = col.ConvertLoose(matchedOpt.Value);
                displayText = matchedOpt.Label;
            }
            else
            {
                var normKey = NormalizeText(cellText);
                var qId = $"{col.Key}::{normKey}";
                _valueAnswers.TryGetValue(qId, out var userAns);
                var effectiveAns = userAns ?? PolicyToAnswer(col.UnknownPolicy);

                if (col.UnknownPolicy != SpreadsheetUnknownValuePolicy.Error)
                {
                    (unknown ??= []).Add(new UnknownEntry(qId, col, cellText, normKey));
                }

                if (effectiveAns is not null)
                {
                    switch (effectiveAns.Action)
                    {
                        case SpreadsheetValueAnswerAction.Map:
                            parsedVal = col.ConvertLoose(effectiveAns.MappedValue);
                            displayText = effectiveAns.MappedLabel ?? effectiveAns.MappedValue ?? cellText;
                            break;
                        case SpreadsheetValueAnswerAction.Create:
                            parsedVal = col.ConvertLoose(cellText);
                            displayText = cellText;
                            created = true;
                            break;
                        case SpreadsheetValueAnswerAction.LeaveEmpty:
                            parsedVal = null;
                            displayText = "";
                            break;
                        case SpreadsheetValueAnswerAction.SkipRows:
                            skippedByValue = true;
                            fieldIssue = new SpreadsheetRowIssue(col.Key, "value.skipped", SpreadsheetIssueLevel.Info, $"Left out: \"{cellText}\" is set to skip its rows", [cellText]);
                            rowIssues.Add(fieldIssue);
                            break;
                    }
                }
                else
                {
                    var code = col.UnknownPolicy == SpreadsheetUnknownValuePolicy.Error ? "value.not-found" : "value.unknown";
                    var msg = col.UnknownPolicy == SpreadsheetUnknownValuePolicy.Error
                        ? $"\"{cellText}\" is not a known value"
                        : $"\"{cellText}\" is not a known value · choose it in Values";
                    fieldIssue = new SpreadsheetRowIssue(col.Key, code, SpreadsheetIssueLevel.Error, msg, [cellText]);
                    rowIssues.Add(fieldIssue);
                }
            }
        }
        else
        {
            if (!TryParseCell(col, cellText, InvariantNumbers, out parsedVal, out var parsedText, out var parseErr, out var localizable, out var parseFailure))
            {
                if (parseFailure is not null)
                {
                    // The column's own parser threw: a failure of the host, so the uploader gets the generic issue and the log the exception.
                    NoteHostFailure($"the parser of the column '{col.Key}'", parseFailure);
                    fieldIssue = RowFailedIssue(col.Key);
                    rowIssues.Add(fieldIssue);
                }
                else
                {
                    // Only a failure of the built-in text reading carries the cell text as an argument, so the component can show it in the
                    // user's locale. A refusal by the column's own parser, or by the property type (1.5 in a whole number column), is shown as written.
                    fieldIssue = new SpreadsheetRowIssue(col.Key, col.Kind.ToString().ToLowerInvariant(), SpreadsheetIssueLevel.Error, parseErr!, localizable ? [cellText] : null);
                    rowIssues.Add(fieldIssue);
                }
            }
            else
            {
                displayText = parsedText ?? cellText;
            }
        }

        // Run field rules on non-empty parsed values
        if (parsedVal is not null && col.Rules is { Count: > 0 })
        {
            for (var ruleIndex = 0; ruleIndex < col.Rules.Count; ruleIndex++)
            {
                var rule = col.Rules[ruleIndex];
                if (_ruleTimeouts.TryGetValue((col.Key, ruleIndex), out var seen) && Schema.RuleTimeoutLimit > 0 && seen >= Schema.RuleTimeoutLimit)
                {
                    // A stopped rule no longer runs its regex, but its values are not waved through: they get the same issue a timeout gets,
                    // so a hostile file cannot make the values after the limit importable.
                    var skipped = _failedRules.Contains((col.Key, ruleIndex))
                        ? RowFailedIssue(col.Key)
                        : new SpreadsheetRowIssue(col.Key, "pattern", rule.Level, "The format could not be checked in time", ["timeout"]);
                    rowIssues.Add(skipped);
                    fieldIssue ??= skipped;
                    continue;
                }
                var passed = RunRule(rule, parsedVal, out var timedOut, out var ruleFailure);
                if (ruleFailure is not null)
                {
                    // The rule could not decide, so the row cannot be trusted whatever the level of the rule: it is blocked like a row the host's setter refuses.
                    // The uploader gets the generic issue, the log gets the exception, and the circuit breaker of the timeouts stops a rule that keeps throwing.
                    var failedCount = _ruleTimeouts.GetValueOrDefault((col.Key, ruleIndex)) + 1;
                    _ruleTimeouts[(col.Key, ruleIndex)] = failedCount;
                    _failedRules.Add((col.Key, ruleIndex));
                    var stopsNow = Schema.RuleTimeoutLimit > 0 && failedCount == Schema.RuleTimeoutLimit;
                    if (stopsNow)
                    {
                        _disabledRules.Add(new SpreadsheetDisabledRule(col.Key, rule.Code, failedCount, SpreadsheetDisabledReason.Failures));
                    }
                    NoteHostFailure($"the rule '{rule.Code}' of the column '{col.Key}'", ruleFailure, stopsNow);
                    var failed = RowFailedIssue(col.Key);
                    rowIssues.Add(failed);
                    fieldIssue ??= failed;
                    continue;
                }
                if (timedOut)
                {
                    var count = _ruleTimeouts.GetValueOrDefault((col.Key, ruleIndex)) + 1;
                    _ruleTimeouts[(col.Key, ruleIndex)] = count;
                    if (Schema.RuleTimeoutLimit > 0 && count == Schema.RuleTimeoutLimit)
                    {
                        _disabledRules.Add(new SpreadsheetDisabledRule(col.Key, rule.Code, count));
                    }
                }
                if (!passed)
                {
                    var ruleIssue = timedOut
                        ? new SpreadsheetRowIssue(col.Key, "pattern", rule.Level, "The format could not be checked in time", ["timeout"])
                        : new SpreadsheetRowIssue(col.Key, rule.Code, rule.Level, rule.Message, rule.MessageArgs);
                    rowIssues.Add(ruleIssue);
                    fieldIssue ??= ruleIssue;
                }
            }
        }

        cellViews[col.Key] = new SpreadsheetCellView(cellText, originalText, displayText, hasEdit, defaulted, created, fieldIssue);
    }

    // Applies the checks that look beyond the row's own cells and builds the public row.
    private SpreadsheetRow BuildRow(ParsedRow pr)
    {
        List<SpreadsheetRowIssue>? extra = null;
        if (_serverRejections.TryGetValue(pr.Index, out var serverErrors))
        {
            (extra ??= []).AddRange(serverErrors);
        }
        if (_asyncIssues.TryGetValue(pr.Index, out var asyncIssues))
        {
            (extra ??= []).AddRange(asyncIssues);
        }

        var duplicateDiscard = false;
        if (pr.DuplicateKey is { } dupKey && _keyGroups.TryGetValue(dupKey, out var group) && group.Count > 1)
        {
            switch (Schema.Duplicates)
            {
                case SpreadsheetDuplicatesPolicy.Error:
                    var other = _parsed[group[0] != pr.Index ? group[0] : group[1]];
                    (extra ??= []).Add(new SpreadsheetRowIssue(Schema.RowKeyField, "row.duplicate", SpreadsheetIssueLevel.Error, $"Same key as row {other.RowNumber}", [other.RowNumber.ToString(CultureInfo.InvariantCulture)]));
                    break;
                case SpreadsheetDuplicatesPolicy.KeepFirst:
                    duplicateDiscard = group[0] != pr.Index;
                    break;
                case SpreadsheetDuplicatesPolicy.KeepLast:
                    duplicateDiscard = group[^1] != pr.Index;
                    break;
            }
        }

        var mode = SpreadsheetRowMode.Create;
        var existingDiscard = false;
        if (RowKeyText(pr) is { Length: > 0 } keyStr && IsExistingKey(keyStr))
        {
            if (Schema.ExistingAction == SpreadsheetExistingAction.Update)
            {
                mode = SpreadsheetRowMode.Update;
            }
            else if (Schema.ExistingAction == SpreadsheetExistingAction.Skip)
            {
                mode = SpreadsheetRowMode.Skip;
                existingDiscard = true;
            }
            else if (Schema.ExistingAction == SpreadsheetExistingAction.Error)
            {
                mode = SpreadsheetRowMode.Update;
                (extra ??= []).Add(new SpreadsheetRowIssue(Schema.RowKeyField, "row.exists", SpreadsheetIssueLevel.Error, "Already stored", []));
            }
        }

        IReadOnlyList<SpreadsheetRowIssue> issues = extra is null ? pr.Issues : [.. pr.Issues, .. extra];

        // Precedence: limit > value > duplicate > existing > manual
        SpreadsheetDiscardReason? discard =
            (EffectiveMaxRows is { } maxR && pr.Index >= maxR) ? SpreadsheetDiscardReason.Limit
            : pr.SkippedByValue ? SpreadsheetDiscardReason.Value
            : duplicateDiscard ? SpreadsheetDiscardReason.Duplicate
            : existingDiscard ? SpreadsheetDiscardReason.Existing
            : _manualDiscards.Contains(pr.Index) ? SpreadsheetDiscardReason.Manual
            : null;

        var hasError = false;
        var hasWarning = false;
        foreach (var issue in issues)
        {
            if (issue.Level == SpreadsheetIssueLevel.Error) hasError = true;
            else if (issue.Level == SpreadsheetIssueLevel.Warning) hasWarning = true;
        }

        var status = discard is not null ? SpreadsheetRowStatus.Discarded
            : hasError ? SpreadsheetRowStatus.Blocking
            : hasWarning ? SpreadsheetRowStatus.Warning
            : SpreadsheetRowStatus.Valid;

        return new SpreadsheetRow(
            pr.Index,
            pr.RowNumber,
            pr.Cells,
            issues,
            status,
            discard,
            mode,
            pr.Edited,
            discard is null && !hasError)
        {
            Values = pr.Values,
        };
    }

    // The key of a row as text, the same for the duplicate check, the existing-record check and the lookup: invariant, so a number or a date key does not depend on the culture.
    private static string KeyText(object? value) => SpreadsheetValueConverter.KeyText(value);

    // The key an existing record is looked up by, or null without a row key.
    private string? RowKeyText(ParsedRow row) => Schema.RowKeyIndex < 0 ? null : row.KeyText ??= KeyText(row.Values[Schema.RowKeyIndex]);

    private bool IsExistingKey(string key)
    {
        if (Schema.IsStoredKey(key)) return true;
        foreach (var found in _lookedUpRecords)
        {
            if (found.Contains(key)) return true;
        }
        return false;
    }

    // Incremental updates

    /// <summary>Re-parses only the specified column (and any columns derived from it via <see cref="SpreadsheetColumnSchema.From"/>) for the given rows, avoiding re-parsing unaffected columns.</summary>
    private void ReparseColumn(IEnumerable<int> rowIndexes, string fieldKey, bool alwaysRebuildQuestions)
    {
        try
        {
            ReparseColumnCore(rowIndexes, fieldKey, alwaysRebuildQuestions);
        }
        finally
        {
            FlushHostFailures();
        }
    }

    private void ReparseColumnCore(IEnumerable<int> rowIndexes, string fieldKey, bool alwaysRebuildQuestions)
    {
        var affectedIndexes = CollectAffectedFieldIndexes(fieldKey);
        if (affectedIndexes.Count == 0) return;

        // If every column in the schema is affected (for example a single-column schema), the full row parse is equivalent and avoids cloning.
        if (affectedIndexes.Count == _fields.Count)
        {
            ReparseRowsCore(rowIndexes, alwaysRebuildQuestions);
            return;
        }

        var affectedKeys = new HashSet<string>(affectedIndexes.Count, StringComparer.Ordinal);
        var affectsRowKey = false;
        foreach (var fi in affectedIndexes)
        {
            affectedKeys.Add(_fields[fi].Column.Key);
            if (fi == Schema.RowKeyIndex) affectsRowKey = true;
        }

        var touched = new HashSet<int>();
        var unknownChanged = false;
        foreach (var rIdx in rowIndexes)
        {
            if (rIdx < 0 || rIdx >= _parsed.Count) continue;
            var old = _parsed[rIdx];
            var fresh = ReparseRowColumns(old, affectedIndexes, affectedKeys, affectsRowKey);
            _parsed[rIdx] = fresh;
            _asyncChecked.Remove(rIdx);
            _asyncIssues.Remove(rIdx);
            MarkAsyncDirty();
            touched.Add(rIdx);
            unknownChanged |= !SameUnknown(old.Unknown, fresh.Unknown);

            if (old.DuplicateKey != fresh.DuplicateKey)
            {
                if (old.DuplicateKey is { } oldKey && IndexRemove(oldKey, rIdx) is { } oldGroup)
                {
                    touched.UnionWith(oldGroup);
                }
                if (fresh.DuplicateKey is { } newKey)
                {
                    touched.UnionWith(IndexAdd(newKey, rIdx));
                }
            }
        }

        if (touched.Count > 0)
        {
            EnsureRowArrayWritable();
            foreach (var t in touched)
            {
                SetRow(t, BuildRow(_parsed[t]));
            }
            BumpRows();
        }
        if (alwaysRebuildQuestions || unknownChanged) RebuildQuestions();
    }

    // Finds the field index for fieldKey plus any columns transitively derived from it via Column.From, in schema order.
    private List<int> CollectAffectedFieldIndexes(string fieldKey)
    {
        var result = new List<int>(1);
        HashSet<string>? transitive = null;
        for (var i = 0; i < _fields.Count; i++)
        {
            var col = _fields[i].Column;
            if (string.Equals(col.Key, fieldKey, StringComparison.Ordinal))
            {
                result.Add(i);
                transitive = new HashSet<string>(StringComparer.Ordinal) { col.Key };
            }
            else if (transitive is not null && !string.IsNullOrEmpty(col.From) && transitive.Contains(col.From))
            {
                result.Add(i);
                transitive.Add(col.Key);
            }
        }
        return result;
    }

    private ParsedRow ReparseRowColumns(ParsedRow old, List<int> affectedIndexes, HashSet<string> affectedKeys, bool affectsRowKey)
    {
        var rIdx = old.Index;
        var rawCells = _dataRows[rIdx];
        var rowValues = (object?[])old.Values.Clone();
        var cellViews = new Dictionary<string, SpreadsheetCellView>(old.Cells, StringComparer.Ordinal);

        var cellIssues = new List<SpreadsheetRowIssue>(old.CellIssues.Count);
        var skippedByValue = false;
        foreach (var issue in old.CellIssues)
        {
            if (issue.Field is not null && affectedKeys.Contains(issue.Field)) continue;
            cellIssues.Add(issue);
            if (issue.Code == "value.skipped") skippedByValue = true;
        }

        List<UnknownEntry>? unknown = null;
        foreach (var u in old.Unknown)
        {
            if (!affectedKeys.Contains(u.Column.Key))
            {
                (unknown ??= []).Add(u);
            }
        }

        foreach (var fieldIndex in affectedIndexes)
        {
            ParseCell(rIdx, old.RowNumber, rawCells, fieldIndex, cellViews, cellIssues, ref unknown,
                out var parsedVal, out var cellSkipped, out _);
            rowValues[fieldIndex] = parsedVal;
            if (cellSkipped) skippedByValue = true;
        }

        // Reparsed entries were appended after retained ones. Restore full-pass field order
        // while preserving the original order of multiple diagnostics on the same field.
        int FieldOrder(string? key)
        {
            for (var i = 0; i < _fields.Count; i++)
                if (_fields[i].Column.Key == key) return i;
            return -1;
        }

        if (cellIssues.Count > 1) cellIssues = cellIssues.OrderBy(issue => FieldOrder(issue.Field)).ToList();
        if (unknown is { Count: > 1 }) unknown = unknown.OrderBy(entry => FieldOrder(entry.Column.Key)).ToList();

        var rowEdited = false;
        foreach (var cv in cellViews.Values)
        {
            if (cv.Edited)
            {
                rowEdited = true;
                break;
            }
        }

        var rowCheckIssues = Schema.CheckRow(rowValues, out var rowFailure);
        if (rowFailure is not null) NoteHostFailure("the row factory, a property setter or ValidateRow", rowFailure);

        List<SpreadsheetRowIssue> allIssues;
        if (rowCheckIssues is { Count: > 0 })
        {
            allIssues = new List<SpreadsheetRowIssue>(cellIssues.Count + rowCheckIssues.Count);
            allIssues.AddRange(cellIssues);
            allIssues.AddRange(rowCheckIssues);
        }
        else
        {
            allIssues = cellIssues;
        }

        var duplicateKey = old.DuplicateKey;
        if (affectsRowKey && Schema.RowKeyIndex >= 0)
        {
            var key = KeyText(rowValues[Schema.RowKeyIndex]).Trim().ToLowerInvariant();
            duplicateKey = string.IsNullOrEmpty(key) ? null : key;
        }

        return new ParsedRow
        {
            Index = rIdx,
            RowNumber = old.RowNumber,
            Values = rowValues,
            Cells = cellViews,
            CellIssues = cellIssues,
            RowCheckIssues = rowCheckIssues,
            Issues = allIssues,
            SkippedByValue = skippedByValue,
            Edited = rowEdited,
            Unknown = unknown is null ? NoUnknown : unknown.ToArray(),
            DuplicateKey = duplicateKey,
        };
    }

    /// <summary>Re-parses the given rows and updates everything that depends on them: the duplicate-key index (and the other rows of the keys concerned), the rows and, when asked or when their unknown values changed, the value questions.</summary>
    private void ReparseRows(IEnumerable<int> rowIndexes, bool alwaysRebuildQuestions)
    {
        try
        {
            ReparseRowsCore(rowIndexes, alwaysRebuildQuestions);
        }
        finally
        {
            FlushHostFailures();
        }
    }

    private void ReparseRowsCore(IEnumerable<int> rowIndexes, bool alwaysRebuildQuestions)
    {
        var touched = new HashSet<int>();
        var unknownChanged = false;
        foreach (var rIdx in rowIndexes)
        {
            if (rIdx < 0 || rIdx >= _parsed.Count) continue;
            var old = _parsed[rIdx];
            var fresh = ParseRow(rIdx);
            _parsed[rIdx] = fresh;
            _asyncChecked.Remove(rIdx);
            _asyncIssues.Remove(rIdx);
            MarkAsyncDirty();
            touched.Add(rIdx);
            unknownChanged |= !SameUnknown(old.Unknown, fresh.Unknown);

            if (old.DuplicateKey != fresh.DuplicateKey)
            {
                if (old.DuplicateKey is { } oldKey && IndexRemove(oldKey, rIdx) is { } oldGroup)
                {
                    touched.UnionWith(oldGroup);
                }
                if (fresh.DuplicateKey is { } newKey)
                {
                    touched.UnionWith(IndexAdd(newKey, rIdx));
                }
            }
        }

        if (touched.Count > 0)
        {
            EnsureRowArrayWritable();
            foreach (var t in touched)
            {
                SetRow(t, BuildRow(_parsed[t]));
            }
            BumpRows();
        }
        if (alwaysRebuildQuestions || unknownChanged) RebuildQuestions();
    }

    private void RefinalizeRows(IEnumerable<int> rowIndexes)
    {
        var any = false;
        foreach (var i in rowIndexes)
        {
            if (i < 0 || i >= _parsed.Count) continue;
            if (!any)
            {
                EnsureRowArrayWritable();
                any = true;
            }
            SetRow(i, BuildRow(_parsed[i]));
        }
        if (any) BumpRows();
    }

    private void RefinalizeAll()
    {
        EnsureRowArrayWritable();
        ResetSummaryCounters();
        for (var i = 0; i < _parsed.Count; i++)
        {
            var row = BuildRow(_parsed[i]);
            _rowArr[i] = row;
            AddRowSummary(row);
        }
        BumpRows();
    }

    private static bool SameUnknown(UnknownEntry[] a, UnknownEntry[] b)
    {
        if (a.Length != b.Length) return false;
        for (var i = 0; i < a.Length; i++)
        {
            if (a[i].Id != b[i].Id || a[i].Raw != b[i].Raw) return false;
        }
        return true;
    }

    // The duplicate-key index: for each normalized key, the ascending indexes of the rows that hold it.
    private List<int> IndexAdd(string key, int row)
    {
        if (!_keyGroups.TryGetValue(key, out var group))
        {
            _keyGroups[key] = group = [];
        }
        var at = group.BinarySearch(row);
        if (at < 0) group.Insert(~at, row);
        return group;
    }

    private List<int>? IndexRemove(string key, int row)
    {
        if (!_keyGroups.TryGetValue(key, out var group)) return null;
        var at = group.BinarySearch(row);
        if (at >= 0) group.RemoveAt(at);
        if (group.Count == 0)
        {
            _keyGroups.Remove(key);
            return null;
        }
        return group;
    }

    // Builds the questions from the unknown values of the parsed rows, in the order they first appear.
    private void RebuildQuestions()
    {
        var tokens = new Dictionary<string, (SpreadsheetColumnSchema Col, string Raw, string Norm, List<int> Rows)>(StringComparer.Ordinal);
        foreach (var pr in _parsed)
        {
            foreach (var u in pr.Unknown)
            {
                if (!tokens.TryGetValue(u.Id, out var entry))
                {
                    entry = (u.Column, u.Raw, u.Normalized, []);
                    tokens[u.Id] = entry;
                }
                entry.Rows.Add(pr.Index);
            }
        }

        var questionList = new List<SpreadsheetValueQuestion>(tokens.Count);
        foreach (var (qId, (col, rawVal, normKey, rowIndices)) in tokens)
        {
            var hasUser = _valueAnswers.TryGetValue(qId, out var uAns);
            var pAns = PolicyToAnswer(col.UnknownPolicy);
            var effective = hasUser ? uAns : pAns;
            var answeredBy = hasUser ? "user" : pAns is not null ? "policy" : null;
            questionList.Add(new SpreadsheetValueQuestion(
                qId,
                col.Key,
                col.EffectiveLabel,
                rawVal,
                normKey,
                rowIndices,
                col.Options ?? [],
                effective,
                answeredBy,
                col.CanCreateOption));
        }
        _questions = questionList;
        _openQuestions = questionList.Where(q => q.IsOpen).ToList();
    }

    // The options of a select column by normalized label, value and alias. When two options claim a text, the first option wins.
    private Dictionary<string, SpreadsheetOption> OptionIndex(SpreadsheetColumnSchema col)
    {
        if (_optionIndexes.TryGetValue(col, out var index)) return index;
        index = new Dictionary<string, SpreadsheetOption>(StringComparer.Ordinal);
        foreach (var opt in col.Options ?? [])
        {
            index.TryAdd(NormalizeText(opt.Label), opt);
            index.TryAdd(NormalizeText(opt.Value), opt);
            if (opt.Aliases is null) continue;
            foreach (var alias in opt.Aliases)
            {
                index.TryAdd(NormalizeText(alias), opt);
            }
        }
        _optionIndexes[col] = index;
        return index;
    }

    private SpreadsheetOption? MatchSelectOption(SpreadsheetColumnSchema col, string text) =>
        col.Options is { Count: > 0 } && OptionIndex(col).TryGetValue(NormalizeText(text), out var option) ? option : null;
}
