using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace Klyroo.Spreadsheet;

/// <summary>
/// Reads an Excel workbook in the Office Open XML format (<c>.xlsx</c>) into a <see cref="SpreadsheetWorkbook"/>, with the
/// base class library only. Every worksheet becomes a sheet (unless <see cref="SpreadsheetWorkbookReadOptions.SkipHiddenSheets"/>
/// is set). Shared, inline and formula strings are read as text, numbers keep the invariant culture (the importer reads them
/// whatever the column's decimal mark), booleans become <c>TRUE</c> or <c>FALSE</c>, OOXML strict ISO-8601 dates (<c>t="d"</c>)
/// and numbers formatted as dates become <c>yyyy-MM-dd</c> (with <c>HH:mm</c> or <c>HH:mm:ss</c> when they have a time).
/// Formulas are not evaluated: the value Excel saved is used, and uncached formulas or Excel error cells can be surfaced as
/// diagnostics via <see cref="SpreadsheetWorkbookReadOptions"/>. The legacy binary format (<c>.xls</c>) is read by
/// <see cref="SpreadsheetXlsReader"/>.
/// </summary>
public static class SpreadsheetXlsxReader
{
    /// <summary>The largest uncompressed size of one part of the file, 256 MB, beyond which the file is refused. The parts read together may hold twice that.</summary>
    public const long MaxPartLength = 256L * 1024 * 1024;

    private const string RelationshipNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string StrictRelationshipNamespace = "http://purl.oclc.org/ooxml/officeDocument/relationships";

    private const string WorksheetRelType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet";
    private const string StrictWorksheetRelType = "http://purl.oclc.org/ooxml/officeDocument/relationships/worksheet";
    private const string SharedStringsRelType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/sharedStrings";
    private const string StrictSharedStringsRelType = "http://purl.oclc.org/ooxml/officeDocument/relationships/sharedStrings";
    private const string StylesRelType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles";
    private const string StrictStylesRelType = "http://purl.oclc.org/ooxml/officeDocument/relationships/styles";
    private const string OfficeDocumentRelType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
    private const string StrictOfficeDocumentRelType = "http://purl.oclc.org/ooxml/officeDocument/relationships/officeDocument";

    // The last row of a worksheet in Excel.
    private const int MaxRows = 1_048_576;
    private const string RowPastTheEnd = "The workbook is corrupt: a cell lies past the last row of a worksheet.";

    private readonly record struct RelationshipInfo(string Target, string? Type, bool External);
    private readonly record struct SheetRef(string Name, string RelId, bool IsHidden);
    private readonly record struct MergedRange(int StartRow, int StartCol, int EndRow, int EndCol);

    /// <summary>Reads a workbook.</summary>
    /// <param name="stream">The file content. It must be seekable; copy a browser or network stream to a <see cref="MemoryStream"/> first.</param>
    /// <param name="fileName">The file name, kept as <see cref="SpreadsheetWorkbook.Name"/>.</param>
    /// <returns>The workbook, with <see cref="SpreadsheetWorkbook.InvariantNumbers"/> set.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidDataException">The content is not an <c>.xlsx</c> workbook (a damaged archive, or a part that is not well-formed XML or declares a document type), a part is larger than <see cref="MaxPartLength"/>, or the parts read together are larger than twice that.</exception>
    public static SpreadsheetWorkbook Read(Stream stream, string fileName) => Read(stream, fileName, MaxPartLength, SpreadsheetWorkbookReadOptions.Default);

    /// <summary>Reads a workbook, with its numbers at the given precision.</summary>
    /// <param name="stream">The file content. It must be seekable; copy a browser or network stream to a <see cref="MemoryStream"/> first.</param>
    /// <param name="fileName">The file name, kept as <see cref="SpreadsheetWorkbook.Name"/>.</param>
    /// <param name="numberPrecision">How number cells are read: every digit Excel stored (<see cref="SpreadsheetNumberPrecision.Exact"/>, what <see cref="Read(Stream, string)"/> does) or the 15 significant digits Excel shows (<see cref="SpreadsheetNumberPrecision.Excel"/>). Dates are not changed.</param>
    /// <returns>The workbook, with <see cref="SpreadsheetWorkbook.InvariantNumbers"/> set.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidDataException">The content is not an <c>.xlsx</c> workbook (a damaged archive, or a part that is not well-formed XML or declares a document type), a part is larger than <see cref="MaxPartLength"/>, or the parts read together are larger than twice that.</exception>
    public static SpreadsheetWorkbook Read(Stream stream, string fileName, SpreadsheetNumberPrecision numberPrecision) =>
        Read(stream, fileName, MaxPartLength, new SpreadsheetWorkbookReadOptions { NumberPrecision = numberPrecision });

    /// <summary>Reads a workbook with the given <see cref="SpreadsheetWorkbookReadOptions"/>.</summary>
    /// <param name="stream">The file content. It must be seekable; copy a browser or network stream to a <see cref="MemoryStream"/> first.</param>
    /// <param name="fileName">The file name, kept as <see cref="SpreadsheetWorkbook.Name"/>.</param>
    /// <param name="options">Controls number precision, hidden sheets and rows, merged cell expansion, Excel error handling and uncached formula handling.</param>
    /// <returns>The workbook, with <see cref="SpreadsheetWorkbook.InvariantNumbers"/> set.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidDataException">The content is not an <c>.xlsx</c> workbook (a damaged archive, or a part that is not well-formed XML or declares a document type), a part is larger than <see cref="MaxPartLength"/>, or the parts read together are larger than twice that.</exception>
    public static SpreadsheetWorkbook Read(Stream stream, string fileName, SpreadsheetWorkbookReadOptions options) =>
        Read(stream, fileName, MaxPartLength, options);

    internal static SpreadsheetWorkbook Read(Stream stream, string fileName, long maxPartLength, SpreadsheetNumberPrecision numberPrecision = SpreadsheetNumberPrecision.Exact) =>
        Read(stream, fileName, maxPartLength, new SpreadsheetWorkbookReadOptions { NumberPrecision = numberPrecision });

    internal static SpreadsheetWorkbook Read(Stream stream, string fileName, long maxPartLength, SpreadsheetWorkbookReadOptions options)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        try
        {
            return ReadArchive(stream, fileName, maxPartLength, options);
        }
        catch (XmlException ex)
        {
            // Malformed XML, and a DTD (refused so that no entity is ever expanded), are damaged files like any other: callers catch InvalidDataException.
            throw new InvalidDataException("The file is not a valid .xlsx workbook: a part of it is not well-formed XML.", ex);
        }
    }

    private static SpreadsheetWorkbook ReadArchive(Stream stream, string fileName, long maxPartLength, SpreadsheetWorkbookReadOptions options)
    {
        ZipArchive zip;
        try
        {
            zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidDataException("The file is not an .xlsx workbook.", ex);
        }

        using (zip)
        {
            // Each part is bounded, and so are all of them together: several sheets of the workbook may name the same part, which would
            // otherwise be decompressed and parsed once per sheet.
            var limits = new PartLimits(maxPartLength, 2 * maxPartLength);
            var parts = new PartIndex(zip, maxPartLength);
            var (workbookPath, workbook) = FindWorkbookPart(parts, limits);
            if (workbook is null)
            {
                throw new InvalidDataException("The file is not an .xlsx workbook: xl/workbook.xml is missing.");
            }

            var workbookDir = DirectoryOf(workbookPath);
            var workbookName = FileNameOf(workbookPath);
            var relsPath = $"{workbookDir}_rels/{workbookName}.rels";

            var (sheetRefs, date1904) = ReadWorkbook(workbook, limits);
            var relationships = ReadRelationships(parts.Find(relsPath), limits);

            var sharedStringsPath = FindRelationshipTarget(relationships, workbookDir, IsSharedStringsRelType) ?? $"{workbookDir}sharedStrings.xml";
            var stylesPath = FindRelationshipTarget(relationships, workbookDir, IsStylesRelType) ?? $"{workbookDir}styles.xml";

            var budget = new SpreadsheetReadBudget();
            var sharedStrings = ReadSharedStrings(parts.Find(sharedStringsPath), budget, limits);
            var dateStyles = ReadDateStyles(parts.Find(stylesPath), limits);

            var sheets = new List<SpreadsheetSheet>();
            foreach (var sheetRef in sheetRefs)
            {
                if (options.SkipHiddenSheets && sheetRef.IsHidden) continue;
                if (!relationships.TryGetValue(sheetRef.RelId, out var rel) || rel.External) continue;

                var path = NormalizeTargetPath(workbookDir, rel.Target);
                if (path is null) continue;

                // Prefer explicit OOXML relationship Type matching (Transitional or Strict). Only fall back to the
                // folder convention when the relationship element omitted Type altogether.
                var isWorksheet = rel.Type is not null
                    ? IsWorksheetRelType(rel.Type)
                    : path.Contains("worksheets/", StringComparison.OrdinalIgnoreCase);
                if (!isWorksheet) continue;

                var part = parts.Find(path);
                if (part is null) continue;
                sheets.Add(ReadSheet(part, sheetRef.Name, sheetRef.IsHidden, sharedStrings, dateStyles, date1904, options, budget, limits));
            }
            if (sheets.Count == 0) throw new InvalidDataException("The workbook has no worksheet.");
            return new SpreadsheetWorkbook(fileName, sheets) { InvariantNumbers = true };
        }
    }

    private static (string Path, ZipArchiveEntry? Entry) FindWorkbookPart(PartIndex parts, PartLimits limits)
    {
        var standard = parts.Find("xl/workbook.xml");
        if (standard is not null) return ("xl/workbook.xml", standard);

        var rootRels = ReadRelationships(parts.Find("_rels/.rels"), limits);
        var discovered = FindRelationshipTarget(rootRels, "", IsOfficeDocumentRelType);
        if (discovered is not null)
        {
            return (discovered, parts.Find(discovered));
        }
        return ("xl/workbook.xml", null);
    }

    private static string? FindRelationshipTarget(Dictionary<string, RelationshipInfo> relationships, string baseDir, Func<string?, bool> matchesType)
    {
        foreach (var rel in relationships.Values)
        {
            if (rel.External || !matchesType(rel.Type)) continue;
            var path = NormalizeTargetPath(baseDir, rel.Target);
            if (path is not null) return path;
        }
        return null;
    }

    private static bool IsWorksheetRelType(string? type) =>
        string.Equals(type, WorksheetRelType, StringComparison.OrdinalIgnoreCase)
        || string.Equals(type, StrictWorksheetRelType, StringComparison.OrdinalIgnoreCase);

    private static bool IsSharedStringsRelType(string? type) =>
        string.Equals(type, SharedStringsRelType, StringComparison.OrdinalIgnoreCase)
        || string.Equals(type, StrictSharedStringsRelType, StringComparison.OrdinalIgnoreCase);

    private static bool IsStylesRelType(string? type) =>
        string.Equals(type, StylesRelType, StringComparison.OrdinalIgnoreCase)
        || string.Equals(type, StrictStylesRelType, StringComparison.OrdinalIgnoreCase);

    private static bool IsOfficeDocumentRelType(string? type) =>
        string.Equals(type, OfficeDocumentRelType, StringComparison.OrdinalIgnoreCase)
        || string.Equals(type, StrictOfficeDocumentRelType, StringComparison.OrdinalIgnoreCase);

    private static string DirectoryOf(string path)
    {
        var slash = path.LastIndexOf('/');
        return slash < 0 ? "" : path[..(slash + 1)];
    }

    private static string FileNameOf(string path)
    {
        var slash = path.LastIndexOf('/');
        return slash < 0 ? path : path[(slash + 1)..];
    }

    // Resolves a relationship Target against baseDir (e.g. "xl/"), normalizing backslashes, percent-encoding,
    // leading slashes, "." and "..". Returns null when the target is empty or escapes above the archive root.
    internal static string? NormalizeTargetPath(string baseDir, string? target)
    {
        if (string.IsNullOrWhiteSpace(target)) return null;
        var clean = target.Trim().Replace('\\', '/');
        if (clean.Contains('%', StringComparison.Ordinal))
        {
            try
            {
                clean = Uri.UnescapeDataString(clean);
            }
            catch (UriFormatException)
            {
                // Keep literal text when malformed escape sequences appear.
            }
        }

        var combined = clean.StartsWith('/') ? clean.TrimStart('/') : baseDir + clean;
        var segments = new List<string>();
        foreach (var rawSegment in combined.Split('/'))
        {
            if (rawSegment.Length == 0 || rawSegment == ".") continue;
            if (rawSegment == "..")
            {
                if (segments.Count == 0) return null;
                segments.RemoveAt(segments.Count - 1);
            }
            else
            {
                segments.Add(rawSegment);
            }
        }
        return segments.Count == 0 ? null : string.Join('/', segments);
    }

    // Finds the parts of the archive by path. An archive that writes its paths with backslashes, a leading slash or another letter case is
    // read too, from an index built once: a workbook can list thousands of sheets, and an archive thousands of entries.
    private sealed class PartIndex(ZipArchive zip, long maxPartLength)
    {
        private Dictionary<string, ZipArchiveEntry>? _byPath;

        internal ZipArchiveEntry? Find(string path)
        {
            var entry = zip.GetEntry(path) ?? Normalized().GetValueOrDefault(path);
            if (entry is not null && entry.Length > maxPartLength)
            {
                throw new InvalidDataException($"The part {path} of the workbook is too large.");
            }
            return entry;
        }

        private Dictionary<string, ZipArchiveEntry> Normalized()
        {
            if (_byPath is not null) return _byPath;
            _byPath = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in zip.Entries) _byPath.TryAdd(entry.FullName.Replace('\\', '/').TrimStart('/'), entry);
            return _byPath;
        }
    }

    // The byte budgets of one read: per part, and for every part read, counted again when a part is read twice.
    private sealed class PartLimits(long maxPartLength, long maxTotalLength)
    {
        private long _total;

        internal long MaxPartLength { get; } = maxPartLength;

        internal void Spend(int bytes)
        {
            _total += bytes;
            if (_total > maxTotalLength)
            {
                throw new InvalidDataException("The workbook is too large: its parts hold too many bytes once decompressed.");
            }
        }
    }

    private static XmlReader Open(ZipArchiveEntry entry, PartLimits limits) =>
        XmlReader.Create(new BoundedReadStream(entry.Open(), limits.MaxPartLength, entry.FullName, limits.Spend), new XmlReaderSettings
        {
            CloseInput = true,
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            IgnoreComments = true,
            IgnoreWhitespace = false,
        });

    private static (List<SheetRef> Sheets, bool Date1904) ReadWorkbook(ZipArchiveEntry entry, PartLimits limits)
    {
        var sheets = new List<SheetRef>();
        var date1904 = false;
        using var xml = Open(entry, limits);
        while (xml.Read())
        {
            if (xml.NodeType != XmlNodeType.Element) continue;
            if (xml.LocalName == "workbookPr")
            {
                var value = xml.GetAttribute("date1904");
                date1904 = value is "1" or "true";
            }
            else if (xml.LocalName == "sheet")
            {
                var name = xml.GetAttribute("name") ?? $"Sheet {sheets.Count + 1}";
                var relId = xml.GetAttribute("id", RelationshipNamespace)
                    ?? xml.GetAttribute("id", StrictRelationshipNamespace)
                    ?? "";
                var state = xml.GetAttribute("state");
                var isHidden = string.Equals(state, "hidden", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(state, "veryHidden", StringComparison.OrdinalIgnoreCase);
                sheets.Add(new SheetRef(name, relId, isHidden));
            }
        }
        return (sheets, date1904);
    }

    private static Dictionary<string, RelationshipInfo> ReadRelationships(ZipArchiveEntry? entry, PartLimits limits)
    {
        var map = new Dictionary<string, RelationshipInfo>(StringComparer.Ordinal);
        if (entry is null) return map;
        using var xml = Open(entry, limits);
        while (xml.Read())
        {
            if (xml.NodeType == XmlNodeType.Element && xml.LocalName == "Relationship"
                && xml.GetAttribute("Id") is { } id && xml.GetAttribute("Target") is { } target)
            {
                var type = xml.GetAttribute("Type");
                var external = string.Equals(xml.GetAttribute("TargetMode"), "External", StringComparison.OrdinalIgnoreCase);
                map[id] = new RelationshipInfo(target, type, external);
            }
        }
        return map;
    }

    private static List<string> ReadSharedStrings(ZipArchiveEntry? entry, SpreadsheetReadBudget budget, PartLimits limits)
    {
        var strings = new List<string>();
        if (entry is null) return strings;
        using var xml = Open(entry, limits);
        StringBuilder? current = null;
        var phoneticDepth = 0;
        var alreadyAdvanced = false;
        while (alreadyAdvanced || xml.Read())
        {
            alreadyAdvanced = false;
            if (xml.NodeType == XmlNodeType.Element)
            {
                switch (xml.LocalName)
                {
                    case "si":
                        current = new StringBuilder();
                        if (xml.IsEmptyElement)
                        {
                            strings.Add("");
                            current = null;
                        }
                        break;
                    case "rPh":
                        if (!xml.IsEmptyElement) phoneticDepth++;
                        break;
                    case "t" when current is not null && phoneticDepth == 0 && !xml.IsEmptyElement:
                        current.Append(xml.ReadElementContentAsString());
                        // ReadElementContentAsString leaves the reader on the following node: process it without skipping.
                        alreadyAdvanced = true;
                        break;
                }
            }
            else if (xml.NodeType == XmlNodeType.EndElement)
            {
                if (xml.LocalName == "rPh") phoneticDepth--;
                else if (xml.LocalName == "si" && current is not null)
                {
                    budget.AddText(current.Length);
                    strings.Add(current.ToString());
                    current = null;
                }
            }
        }
        return strings;
    }

    // The indexes of cellXfs entries whose number format displays a date or a time.
    private static HashSet<int> ReadDateStyles(ZipArchiveEntry? entry, PartLimits limits)
    {
        var result = new HashSet<int>();
        if (entry is null) return result;
        var customDateFormats = new HashSet<int>();
        using var xml = Open(entry, limits);
        var inCellXfs = false;
        var xfIndex = 0;
        while (xml.Read())
        {
            if (xml.NodeType == XmlNodeType.Element)
            {
                if (xml.LocalName == "numFmt"
                    && int.TryParse(xml.GetAttribute("numFmtId"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)
                    && SpreadsheetDateFormats.IsDateFormatCode(xml.GetAttribute("formatCode")))
                {
                    customDateFormats.Add(id);
                }
                else if (xml.LocalName == "cellXfs")
                {
                    inCellXfs = !xml.IsEmptyElement;
                    xfIndex = 0;
                }
                else if (inCellXfs && xml.LocalName == "xf")
                {
                    if (int.TryParse(xml.GetAttribute("numFmtId"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var fmt)
                        && (SpreadsheetDateFormats.IsBuiltInDate(fmt) || customDateFormats.Contains(fmt)))
                    {
                        result.Add(xfIndex);
                    }
                    xfIndex++;
                }
            }
            else if (xml.NodeType == XmlNodeType.EndElement && xml.LocalName == "cellXfs")
            {
                inCellXfs = false;
            }
        }
        return result;
    }

    private static SpreadsheetSheet ReadSheet(
        ZipArchiveEntry entry,
        string name,
        bool isHidden,
        List<string> sharedStrings,
        HashSet<int> dateStyles,
        bool date1904,
        SpreadsheetWorkbookReadOptions options,
        SpreadsheetReadBudget budget,
        PartLimits limits)
    {
        var expandMerged = options.ExpandMergedCells;
        var rows = expandMerged ? null : new List<IReadOnlyList<string>>();
        var rowNumbers = expandMerged ? null : new List<int>();
        var rowsByNumber = expandMerged ? new Dictionary<int, List<string>>() : null;
        HashSet<int>? hiddenRows = expandMerged && options.SkipHiddenRows ? [] : null;
        List<MergedRange>? mergedRanges = expandMerged ? [] : null;
        Dictionary<(int RowNumber, int ColumnIndex), SpreadsheetCellDiagnostic>? diagnostics = null;

        using var xml = Open(entry, limits);

        List<string>? cells = null;
        var rowNumber = 0;
        var rowHidden = false;
        var rowHasDiagnostic = false;
        var nextColumn = 0;
        string? cellType = null;
        var cellStyle = -1;
        var cellColumn = 0;
        string? cellValue = null;
        string? cellFormula = null;
        var cellHasFormula = false;
        var cellHasValueElement = false;
        var inCell = false;
        var inRow = false;

        void EndRow()
        {
            if (!inRow) return;
            inRow = false;
            if (cells is null) return;
            if (expandMerged)
            {
                while (cells.Count > 0 && cells[^1].Length == 0) cells.RemoveAt(cells.Count - 1);
                if (cells.Count > 0 || rowHasDiagnostic)
                {
                    rowsByNumber![rowNumber] = cells;
                }
            }
            else
            {
                while (cells.Count > 0 && cells[^1].Length == 0) cells.RemoveAt(cells.Count - 1);
                if (cells.Count > 0 || rowHasDiagnostic)
                {
                    rows!.Add(cells);
                    rowNumbers!.Add(rowNumber);
                }
            }
            cells = null;
        }

        void RecordDiagnostic(int rNum, int colIdx, SpreadsheetCellDiagnosticKind kind, string? rawText)
        {
            diagnostics ??= [];
            diagnostics[(rNum, colIdx)] = new SpreadsheetCellDiagnostic(rNum, colIdx, kind, rawText);
            rowHasDiagnostic = true;
        }

        void EndCell()
        {
            if (!inCell) return;
            inCell = false;
            if (cells is null) return;

            var trimmedRaw = cellValue?.Trim();
            // openpyxl and others write <v></v> for a formula they did not calculate. Excel writes that only for a text result (t="str").
            var isUncachedFormula = cellHasFormula && (!cellHasValueElement || (string.IsNullOrEmpty(trimmedRaw) && cellType != "str"));
            var isExcelError = !string.IsNullOrEmpty(trimmedRaw)
                && (cellType == "e" || (cellType == "str" && SpreadsheetExcelErrors.IsErrorText(trimmedRaw)));

            string text;
            if (isExcelError)
            {
                var errorText = trimmedRaw ?? "";
                switch (options.ExcelErrorPolicy)
                {
                    case SpreadsheetExcelErrorPolicy.TreatAsEmpty:
                        text = "";
                        break;
                    case SpreadsheetExcelErrorPolicy.TreatAsIssue:
                        text = errorText;
                        RecordDiagnostic(rowNumber, cellColumn, SpreadsheetCellDiagnosticKind.ExcelError, errorText);
                        break;
                    default:
                        text = errorText;
                        break;
                }
            }
            else if (isUncachedFormula)
            {
                text = "";
                if (options.UncachedFormulaPolicy == SpreadsheetUncachedFormulaPolicy.Warn)
                {
                    RecordDiagnostic(rowNumber, cellColumn, SpreadsheetCellDiagnosticKind.UncachedFormulaWarning, cellFormula);
                }
                else if (options.UncachedFormulaPolicy == SpreadsheetUncachedFormulaPolicy.Error)
                {
                    RecordDiagnostic(rowNumber, cellColumn, SpreadsheetCellDiagnosticKind.UncachedFormulaError, cellFormula);
                }
            }
            else
            {
                text = CellText(cellType, cellStyle, cellValue, sharedStrings, dateStyles, date1904, options.NumberPrecision).Trim();
            }

            budget.Place(cells, cellColumn, text);
            nextColumn = cellColumn + 1;
        }

        var alreadyAdvanced = false;
        while (alreadyAdvanced || xml.Read())
        {
            alreadyAdvanced = false;
            if (xml.NodeType == XmlNodeType.Element)
            {
                switch (xml.LocalName)
                {
                    case "row":
                        EndRow();
                        rowNumber = int.TryParse(xml.GetAttribute("r"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var r) ? r : rowNumber + 1;
                        if (rowNumber > MaxRows) throw new InvalidDataException(RowPastTheEnd);
                        var hiddenAttr = xml.GetAttribute("hidden");
                        rowHidden = hiddenAttr is "1" or "true";
                        if (rowHidden && hiddenRows is not null) hiddenRows.Add(rowNumber);
                        rowHasDiagnostic = false;
                        nextColumn = 0;
                        inRow = true;
                        // When skipping hidden rows without merged-cell expansion, ignore cells inside hidden rows directly.
                        cells = (!expandMerged && options.SkipHiddenRows && rowHidden) ? null : [];
                        if (xml.IsEmptyElement) EndRow();
                        break;
                    case "c" when cells is not null:
                        cellType = xml.GetAttribute("t");
                        cellStyle = int.TryParse(xml.GetAttribute("s"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var s) ? s : -1;
                        cellColumn = ColumnIndex(xml.GetAttribute("r")) ?? nextColumn;
                        cellValue = null;
                        cellFormula = null;
                        cellHasFormula = false;
                        cellHasValueElement = false;
                        inCell = true;
                        if (xml.IsEmptyElement) EndCell();
                        break;
                    case "f" when inCell:
                        cellHasFormula = true;
                        if (!xml.IsEmptyElement)
                        {
                            var formula = xml.ReadElementContentAsString();
                            cellFormula = formula.Length > 256 ? formula[..256] : formula;
                            alreadyAdvanced = true;
                        }
                        break;
                    case "v" when inCell:
                        cellHasValueElement = true;
                        if (!xml.IsEmptyElement)
                        {
                            cellValue = xml.ReadElementContentAsString();
                            alreadyAdvanced = true;
                        }
                        break;
                    case "t" when inCell && cellType == "inlineStr":
                        cellHasValueElement = true;
                        if (!xml.IsEmptyElement)
                        {
                            cellValue = (cellValue ?? "") + xml.ReadElementContentAsString();
                            alreadyAdvanced = true;
                        }
                        break;
                    case "mergeCell" when expandMerged:
                        if (TryParseRange(xml.GetAttribute("ref"), out var range))
                        {
                            mergedRanges!.Add(range);
                        }
                        break;
                }
            }
            else if (xml.NodeType == XmlNodeType.EndElement)
            {
                if (xml.LocalName == "c" && inCell) EndCell();
                else if (xml.LocalName == "row") EndRow();
            }
        }
        EndRow();

        if (expandMerged)
        {
            ExpandMerges(rowsByNumber!, mergedRanges!, hiddenRows, ref diagnostics, budget);
            rows = new List<IReadOnlyList<string>>(rowsByNumber!.Count);
            rowNumbers = new List<int>(rowsByNumber.Count);

            var diagnosticRows = diagnostics is { Count: > 0 }
                ? diagnostics.Keys.Select(k => k.RowNumber).ToHashSet()
                : null;

            foreach (var rNum in rowsByNumber.Keys.Order())
            {
                if (hiddenRows is not null && hiddenRows.Contains(rNum)) continue;
                var rowCells = rowsByNumber[rNum];
                while (rowCells.Count > 0 && rowCells[^1].Length == 0) rowCells.RemoveAt(rowCells.Count - 1);
                if (rowCells.Count == 0 && (diagnosticRows is null || !diagnosticRows.Contains(rNum))) continue;
                rows.Add(rowCells);
                rowNumbers.Add(rNum);
            }
        }

        IReadOnlyList<SpreadsheetCellDiagnostic>? diagList = null;
        if (diagnostics is { Count: > 0 })
        {
            if (hiddenRows is { Count: > 0 })
            {
                diagList = diagnostics.Values.Where(d => !hiddenRows.Contains(d.RowNumber)).ToArray();
                if (diagList.Count == 0) diagList = null;
            }
            else
            {
                diagList = [.. diagnostics.Values];
            }
        }

        return new SpreadsheetSheet(name, rows!, rowNumbers!)
        {
            IsHidden = isHidden,
            CellDiagnostics = diagList,
        };
    }

    private static void ExpandMerges(
        Dictionary<int, List<string>> rowsByNumber,
        List<MergedRange> mergedRanges,
        HashSet<int>? hiddenRows,
        ref Dictionary<(int RowNumber, int ColumnIndex), SpreadsheetCellDiagnostic>? diagnostics,
        SpreadsheetReadBudget budget)
    {
        foreach (var range in mergedRanges)
        {
            string topLeft = "";
            if (rowsByNumber.TryGetValue(range.StartRow, out var startCells) && range.StartCol < startCells.Count)
            {
                topLeft = startCells[range.StartCol];
            }

            SpreadsheetCellDiagnostic? topLeftDiag = null;
            diagnostics?.TryGetValue((range.StartRow, range.StartCol), out topLeftDiag);

            if (topLeft.Length == 0 && topLeftDiag is null) continue;

            budget.AddMerged((long)(range.EndRow - range.StartRow + 1) * (range.EndCol - range.StartCol + 1));

            for (var r = range.StartRow; r <= range.EndRow; r++)
            {
                if (hiddenRows is not null && hiddenRows.Contains(r)) continue;
                if (!rowsByNumber.TryGetValue(r, out var targetRow))
                {
                    targetRow = [];
                    rowsByNumber[r] = targetRow;
                }

                for (var c = range.StartCol; c <= range.EndCol; c++)
                {
                    if (r == range.StartRow && c == range.StartCol) continue;
                    var existing = c < targetRow.Count ? targetRow[c] : "";
                    if (existing.Length == 0 && topLeft.Length > 0)
                    {
                        budget.Place(targetRow, c, topLeft);
                    }
                    if (topLeftDiag is not null)
                    {
                        diagnostics ??= [];
                        diagnostics.TryAdd((r, c), topLeftDiag with { RowNumber = r, ColumnIndex = c });
                    }
                }
            }
        }
    }

    private static bool TryParseRange(string? reference, out MergedRange range)
    {
        range = default;
        if (string.IsNullOrWhiteSpace(reference)) return false;
        var colon = reference.IndexOf(':');
        if (colon <= 0 || colon >= reference.Length - 1) return false;
        if (!TryParseCellRef(reference.AsSpan(0, colon), out var r1, out var c1)
            || !TryParseCellRef(reference.AsSpan(colon + 1), out var r2, out var c2))
        {
            return false;
        }
        if (r1 > r2 || c1 > c2) return false;
        range = new MergedRange(r1, c1, r2, c2);
        return true;
    }

    private static bool TryParseCellRef(ReadOnlySpan<char> reference, out int row, out int col)
    {
        row = 0;
        col = 0;
        var i = 0;
        while (i < reference.Length && reference[i] == '$') i++;
        var colIndex = 0;
        var letters = 0;
        while (i < reference.Length)
        {
            var c = reference[i];
            if (c is >= 'A' and <= 'Z') colIndex = colIndex * 26 + (c - 'A' + 1);
            else if (c is >= 'a' and <= 'z') colIndex = colIndex * 26 + (c - 'a' + 1);
            else break;
            letters++;
            i++;
            if (colIndex > SpreadsheetSheet.MaxColumns)
            {
                throw new InvalidDataException("The workbook is corrupt: a cell lies past the last column of a worksheet.");
            }
        }
        if (letters == 0) return false;
        if (i < reference.Length && reference[i] == '$') i++;
        if (i >= reference.Length || !int.TryParse(reference[i..], NumberStyles.None, CultureInfo.InvariantCulture, out row) || row < 1)
        {
            return false;
        }
        if (row > MaxRows) throw new InvalidDataException(RowPastTheEnd);
        col = colIndex - 1;
        return true;
    }

    private static string CellText(string? type, int style, string? raw, List<string> sharedStrings, HashSet<int> dateStyles, bool date1904, SpreadsheetNumberPrecision numberPrecision)
    {
        if (raw is null) return "";
        switch (type)
        {
            case "s":
                return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var index) && index >= 0 && index < sharedStrings.Count
                    ? sharedStrings[index]
                    : "";
            case "b":
                return raw.Trim() == "1" ? "TRUE" : "FALSE";
            case "d":
                return SpreadsheetDateFormats.FormatIsoDate(raw);
            case "inlineStr":
            case "str":
            case "e":
                return raw;
        }

        if (style >= 0 && dateStyles.Contains(style)
            && double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var serial))
        {
            return SpreadsheetDateFormats.FormatSerial(serial, date1904) ?? raw;
        }
        // A number cell ("n", the default type) holds the shortest text of the binary value: 0.1 + 0.2 is saved as 0.30000000000000004.
        if (numberPrecision == SpreadsheetNumberPrecision.Excel && type is null or "n"
            && double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            && SpreadsheetExcelNumber.Rounded(number) is { } rounded)
        {
            return rounded;
        }
        return raw;
    }

    // "BC12" -> 54 (0-based). Null when the reference has no column letters. A column past XFD, the last one of Excel, is refused
    // before the index can overflow.
    private static int? ColumnIndex(string? reference)
    {
        if (string.IsNullOrEmpty(reference)) return null;
        var index = 0;
        var letters = 0;
        foreach (var c in reference)
        {
            if (c is >= 'A' and <= 'Z') index = index * 26 + (c - 'A' + 1);
            else if (c is >= 'a' and <= 'z') index = index * 26 + (c - 'a' + 1);
            else break;
            letters++;
            if (index > SpreadsheetSheet.MaxColumns) throw new InvalidDataException("The workbook is corrupt: a cell lies past the last column of a worksheet.");
        }
        return letters == 0 ? null : index - 1;
    }

    // Enforces maxPartLength on actual decompressed bytes read, not just the untrusted ZIP central directory header.
    internal sealed class BoundedReadStream(Stream inner, long maxBytes, string partName, Action<int>? spend = null) : Stream
    {
        private long _read;

        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => _read; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override int Read(byte[] buffer, int offset, int count) => Count(inner.Read(buffer, offset, count));
        public override int Read(Span<byte> buffer) => Count(inner.Read(buffer));

        public override int ReadByte()
        {
            var value = inner.ReadByte();
            if (value >= 0) Count(1);
            return value;
        }

        private int Count(int bytes)
        {
            if (bytes <= 0) return bytes;
            _read += bytes;
            if (_read > maxBytes)
            {
                throw new InvalidDataException($"The part {partName} of the workbook is too large.");
            }
            spend?.Invoke(bytes);
            return bytes;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) inner.Dispose();
            base.Dispose(disposing);
        }
    }
}
