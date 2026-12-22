using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace Klyroo.Spreadsheet;

/// <summary>
/// Reads an Excel workbook in the Office Open XML format (<c>.xlsx</c>) into a <see cref="SpreadsheetWorkbook"/>, with the
/// base class library only. Every worksheet becomes a sheet. Shared, inline and formula strings are read as text, numbers
/// keep the invariant culture (the importer reads them whatever the column's decimal mark), booleans become <c>TRUE</c>
/// or <c>FALSE</c>, and numbers formatted as dates become <c>yyyy-MM-dd</c> (with <c>HH:mm</c> or <c>HH:mm:ss</c> when
/// they have a time). Formulas are not evaluated: the value Excel saved is used. The legacy binary format (<c>.xls</c>) is
/// read by <see cref="SpreadsheetXlsReader"/>.
/// </summary>
public static class SpreadsheetXlsxReader
{
    /// <summary>The largest uncompressed size of one part of the file, 256 MB, beyond which the file is refused. The parts read together may hold twice that.</summary>
    public const long MaxPartLength = 256L * 1024 * 1024;

    private const string RelationshipNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>Reads a workbook.</summary>
    /// <param name="stream">The file content. It must be seekable; copy a browser or network stream to a <see cref="MemoryStream"/> first.</param>
    /// <param name="fileName">The file name, kept as <see cref="SpreadsheetWorkbook.Name"/>.</param>
    /// <returns>The workbook, with <see cref="SpreadsheetWorkbook.InvariantNumbers"/> set.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidDataException">The content is not an <c>.xlsx</c> workbook (a damaged archive, or a part that is not well-formed XML or declares a document type), a part is larger than <see cref="MaxPartLength"/>, or the parts read together are larger than twice that.</exception>
    public static SpreadsheetWorkbook Read(Stream stream, string fileName) => Read(stream, fileName, MaxPartLength);

    /// <summary>Reads a workbook, with its numbers at the given precision.</summary>
    /// <param name="stream">The file content. It must be seekable; copy a browser or network stream to a <see cref="MemoryStream"/> first.</param>
    /// <param name="fileName">The file name, kept as <see cref="SpreadsheetWorkbook.Name"/>.</param>
    /// <param name="numberPrecision">How number cells are read: every digit Excel stored (<see cref="SpreadsheetNumberPrecision.Exact"/>, what <see cref="Read(Stream, string)"/> does) or the 15 significant digits Excel shows (<see cref="SpreadsheetNumberPrecision.Excel"/>). Dates are not changed.</param>
    /// <returns>The workbook, with <see cref="SpreadsheetWorkbook.InvariantNumbers"/> set.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidDataException">The content is not an <c>.xlsx</c> workbook (a damaged archive, or a part that is not well-formed XML or declares a document type), a part is larger than <see cref="MaxPartLength"/>, or the parts read together are larger than twice that.</exception>
    public static SpreadsheetWorkbook Read(Stream stream, string fileName, SpreadsheetNumberPrecision numberPrecision) => Read(stream, fileName, MaxPartLength, numberPrecision);

    internal static SpreadsheetWorkbook Read(Stream stream, string fileName, long maxPartLength, SpreadsheetNumberPrecision numberPrecision = SpreadsheetNumberPrecision.Exact)
    {
        ArgumentNullException.ThrowIfNull(stream);
        try
        {
            return ReadArchive(stream, fileName, maxPartLength, numberPrecision);
        }
        catch (XmlException ex)
        {
            // Malformed XML, and a DTD (refused so that no entity is ever expanded), are damaged files like any other: callers catch InvalidDataException.
            throw new InvalidDataException("The file is not a valid .xlsx workbook: a part of it is not well-formed XML.", ex);
        }
    }

    private static SpreadsheetWorkbook ReadArchive(Stream stream, string fileName, long maxPartLength, SpreadsheetNumberPrecision numberPrecision)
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
            var workbook = Entry(zip, "xl/workbook.xml", maxPartLength) ?? throw new InvalidDataException("The file is not an .xlsx workbook: xl/workbook.xml is missing.");
            var (sheetRefs, date1904) = ReadWorkbook(workbook, limits);
            var targets = ReadRelationships(Entry(zip, "xl/_rels/workbook.xml.rels", maxPartLength), limits);
            var budget = new SpreadsheetReadBudget();
            var sharedStrings = ReadSharedStrings(Entry(zip, "xl/sharedStrings.xml", maxPartLength), budget, limits);
            var dateStyles = ReadDateStyles(Entry(zip, "xl/styles.xml", maxPartLength), limits);

            var sheets = new List<SpreadsheetSheet>();
            foreach (var (name, relId) in sheetRefs)
            {
                if (!targets.TryGetValue(relId, out var target)) continue;
                var path = target.StartsWith('/') ? target.TrimStart('/') : "xl/" + target;
                var part = Entry(zip, path, maxPartLength);
                if (part is null || !path.Contains("worksheets/", StringComparison.OrdinalIgnoreCase)) continue;
                sheets.Add(ReadSheet(part, name, sharedStrings, dateStyles, date1904, numberPrecision, budget, limits));
            }
            if (sheets.Count == 0) throw new InvalidDataException("The workbook has no worksheet.");
            return new SpreadsheetWorkbook(fileName, sheets) { InvariantNumbers = true };
        }
    }

    private static ZipArchiveEntry? Entry(ZipArchive zip, string path, long maxPartLength)
    {
        var entry = zip.GetEntry(path) ?? zip.Entries.FirstOrDefault(e => string.Equals(e.FullName, path, StringComparison.OrdinalIgnoreCase));
        if (entry is not null && entry.Length > maxPartLength)
        {
            throw new InvalidDataException($"The part {path} of the workbook is too large.");
        }
        return entry;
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

    private static (List<(string Name, string RelId)> Sheets, bool Date1904) ReadWorkbook(ZipArchiveEntry entry, PartLimits limits)
    {
        var sheets = new List<(string, string)>();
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
                var relId = xml.GetAttribute("id", RelationshipNamespace) ?? "";
                sheets.Add((name, relId));
            }
        }
        return (sheets, date1904);
    }

    private static Dictionary<string, string> ReadRelationships(ZipArchiveEntry? entry, PartLimits limits)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        if (entry is null) return map;
        using var xml = Open(entry, limits);
        while (xml.Read())
        {
            if (xml.NodeType == XmlNodeType.Element && xml.LocalName == "Relationship"
                && xml.GetAttribute("Id") is { } id && xml.GetAttribute("Target") is { } target)
            {
                map[id] = target;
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
        while (xml.Read())
        {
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
                        // ReadElementContentAsString leaves the reader on the next node, which may be the </si>.
                        if (xml.NodeType == XmlNodeType.EndElement && xml.LocalName == "si")
                        {
                            budget.AddText(current.Length);
                            strings.Add(current.ToString());
                            current = null;
                        }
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

    private static SpreadsheetSheet ReadSheet(ZipArchiveEntry entry, string name, List<string> sharedStrings, HashSet<int> dateStyles, bool date1904, SpreadsheetNumberPrecision numberPrecision, SpreadsheetReadBudget budget, PartLimits limits)
    {
        var rows = new List<IReadOnlyList<string>>();
        var rowNumbers = new List<int>();
        using var xml = Open(entry, limits);

        List<string>? cells = null;
        var rowNumber = 0;
        var nextColumn = 0;
        string? cellType = null;
        var cellStyle = -1;
        var cellColumn = 0;
        string? cellValue = null;
        var inCell = false;

        void EndRow()
        {
            if (cells is null) return;
            while (cells.Count > 0 && cells[^1].Length == 0) cells.RemoveAt(cells.Count - 1);
            if (cells.Count > 0)
            {
                rows.Add(cells);
                rowNumbers.Add(rowNumber);
            }
            cells = null;
        }

        void EndCell()
        {
            if (cells is null) return;
            var text = CellText(cellType, cellStyle, cellValue, sharedStrings, dateStyles, date1904, numberPrecision).Trim();
            budget.Place(cells, cellColumn, text);
            nextColumn = cellColumn + 1;
            inCell = false;
        }

        while (xml.Read())
        {
            if (xml.NodeType == XmlNodeType.Element)
            {
                switch (xml.LocalName)
                {
                    case "row":
                        EndRow();
                        rowNumber = int.TryParse(xml.GetAttribute("r"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var r) ? r : rowNumber + 1;
                        nextColumn = 0;
                        cells = [];
                        if (xml.IsEmptyElement) EndRow();
                        break;
                    case "c" when cells is not null:
                        cellType = xml.GetAttribute("t");
                        cellStyle = int.TryParse(xml.GetAttribute("s"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var s) ? s : -1;
                        cellColumn = ColumnIndex(xml.GetAttribute("r")) ?? nextColumn;
                        cellValue = null;
                        inCell = true;
                        if (xml.IsEmptyElement) EndCell();
                        break;
                    case "v" when inCell && !xml.IsEmptyElement:
                        cellValue = xml.ReadElementContentAsString();
                        if (xml.NodeType == XmlNodeType.EndElement && xml.LocalName == "c") EndCell();
                        break;
                    case "t" when inCell && cellType == "inlineStr" && !xml.IsEmptyElement:
                        cellValue = (cellValue ?? "") + xml.ReadElementContentAsString();
                        if (xml.NodeType == XmlNodeType.EndElement && xml.LocalName == "c") EndCell();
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
        return new SpreadsheetSheet(name, rows, rowNumbers);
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
