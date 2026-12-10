using AnonGee.Core.Geometry2D;
using System.Text;
using AnonGee.Core.Structural;

namespace AnonGee.Core.RcAutomation;

/// <summary>
/// Reads an RC Automation workbook and turns its cells into objects. Ported from
/// <c>rc_automation/excel_engine.py</c>.
/// </summary>
/// <remarks>
/// Two halves, and the seam matters. Reading a file produces plain grids of text (Excel
/// workbooks through a delegate the caller supplies, so Core never references a spreadsheet
/// library; delimited text here). <see cref="ParseGrids"/> does everything else (finding the
/// header, matching columns, coercing cells) from plain lists, so every rule is testable
/// with hand-written rows. A workbook that cannot be read produces an issue with a sentence
/// the user can act on, never an exception.
/// </remarks>
public static class ScheduleReader
{
    /// <summary>Rows searched for a header: real schedules carry a title block above the table.</summary>
    public const int MaxHeaderScanRows = 12;

    /// <summary>The first cell of a row that starts a new sheet in a single-file workbook.</summary>
    public const string SheetMarker = "#SHEET";

    /// <summary>Pre-2007 and binary workbooks: refused with a Save As instruction.</summary>
    public static readonly IReadOnlyList<string> LegacyExtensions = [".xls", ".xlsb"];

    /// <summary>Excel workbooks the reader delegate can open.</summary>
    public static readonly IReadOnlyList<string> ReadableExtensions = [".xlsx", ".xlsm", ".xltx", ".xltm"];

    /// <summary>Delimited text: Revit's own schedule export writes tab-separated text.</summary>
    public static readonly IReadOnlyList<string> TextExtensions = [".csv", ".tsv", ".txt"];

    internal enum Kind
    {
        Text,
        Number,
        Count,
        Shape,
        Outline,
    }

    internal sealed record ColumnSpec(string Attr, string Header, bool Required, Kind Kind, params string[] Aliases);

    private static readonly ColumnSpec[] FootingTypeColumns =
    [
        new("type_mark", "TypeMark", true, Kind.Text, "Mark", "FootingMark", "Type"),
        new("length_mm", "Length", true, Kind.Number, "L"),
        new("width_mm", "Width", true, Kind.Number, "B", "W"),
        new("thickness_mm", "Thickness", true, Kind.Number, "Depth", "D", "T"),
        new("cover_top_mm", "CoverTop", true, Kind.Number, "TopCover"),
        new("cover_bottom_mm", "CoverBottom", true, Kind.Number, "BottomCover"),
        new("cover_side_mm", "CoverSide", true, Kind.Number, "SideCover"),
        new("concrete", "Concrete", false, Kind.Text, "Grade", "ConcreteGrade"),
        new("comments", "Comments", false, Kind.Text, "Remarks", "Note", "Notes"),
    ];

    private static readonly ColumnSpec[] ColumnTypeColumns =
    [
        new("type_mark", "TypeMark", true, Kind.Text, "Mark", "ColumnMark", "Type"),
        new("width_mm", "Width", true, Kind.Number, "B", "W"),
        new("depth_mm", "Depth", true, Kind.Number, "D", "H"),
        new("cover_mm", "Cover", true, Kind.Number, "ClearCover"),
        new("concrete", "Concrete", false, Kind.Text, "Grade", "ConcreteGrade"),
        new("comments", "Comments", false, Kind.Text, "Remarks", "Note", "Notes"),
    ];

    private static readonly ColumnSpec[] FootingRebarColumns =
    [
        new("type_mark", "TypeMark", true, Kind.Text, "FootingMark", "Mark"),
        new("layer", "Layer", true, Kind.Text, "Position"),
        new("direction", "Direction", true, Kind.Text, "Dir", "Axis"),
        new("bar_type", "BarType", false, Kind.Text, "Type", "RebarType", "Grade"),
        new("diameter_mm", "Diameter", true, Kind.Number, "Dia", "Phi", "Size"),
        new("count", "Count", false, Kind.Count, "Nos", "No", "Number", "Qty"),
        new("spacing_mm", "Spacing", false, Kind.Number, "Pitch", "CC", "Centres"),
        new("shape_code", "ShapeCode", true, Kind.Shape, "Shape", "Code"),
        new("end_cover_mm", "EndCover", false, Kind.Number, "SideCover"),
        new("comments", "Comments", false, Kind.Text, "Remarks", "Note", "Notes"),
    ];

    private static readonly ColumnSpec[] ColumnRebarColumns =
    [
        new("type_mark", "TypeMark", true, Kind.Text, "ColumnMark", "Mark"),
        new("bar_role", "BarRole", true, Kind.Text, "Role", "BarKind"),
        new("bar_type", "BarType", false, Kind.Text, "Type", "RebarType", "Grade"),
        new("diameter_mm", "Diameter", true, Kind.Number, "Dia", "Phi", "Size"),
        new("count", "Count", false, Kind.Count, "Nos", "No", "Number", "Qty"),
        new("spacing_mm", "Spacing", false, Kind.Number, "Pitch", "CC", "Centres"),
        new("shape_code", "ShapeCode", true, Kind.Shape, "Shape", "Code"),
        new("spacing_end_mm", "SpacingEnd", false, Kind.Number, "EndSpacing", "ConfinedSpacing"),
        new("confinement_length_mm", "ConfinementLength", false, Kind.Number, "Lo", "ConfinementZone"),
        new("comments", "Comments", false, Kind.Text, "Remarks", "Note", "Notes"),
    ];

    private static readonly ColumnSpec[] FootingPlacementColumns =
    [
        new("mark", "Mark", true, Kind.Text, "FootingMark", "Instance"),
        new("type_mark", "TypeMark", true, Kind.Text, "Type", "FootingType"),
        new("grid_x", "GridX", false, Kind.Text, "GridRefX", "AxisX"),
        new("grid_y", "GridY", false, Kind.Text, "GridRefY", "AxisY"),
        new("x_mm", "X", false, Kind.Number, "Easting", "XCoord"),
        new("y_mm", "Y", false, Kind.Number, "Northing", "YCoord"),
        new("level", "Level", true, Kind.Text, "BaseLevel", "Storey"),
        new("top_offset_mm", "TopOffset", false, Kind.Number, "Offset"),
        new("rotation_deg", "Rotation", false, Kind.Number, "Angle"),
        new("outline", "Outline", false, Kind.Outline, "Shape", "Polygon"),
    ];

    private static readonly ColumnSpec[] ColumnPlacementColumns =
    [
        new("mark", "Mark", true, Kind.Text, "ColumnMark", "Instance"),
        new("type_mark", "TypeMark", true, Kind.Text, "Type", "ColumnType"),
        new("grid_x", "GridX", false, Kind.Text, "GridRefX", "AxisX"),
        new("grid_y", "GridY", false, Kind.Text, "GridRefY", "AxisY"),
        new("x_mm", "X", false, Kind.Number, "Easting", "XCoord"),
        new("y_mm", "Y", false, Kind.Number, "Northing", "YCoord"),
        new("base_level", "BaseLevel", true, Kind.Text, "Level", "FromLevel"),
        new("base_offset_mm", "BaseOffset", false, Kind.Number, "BottomOffset"),
        new("top_level", "TopLevel", true, Kind.Text, "ToLevel"),
        new("top_offset_mm", "TopOffset", false, Kind.Number, "UpperOffset"),
        new("rotation_deg", "Rotation", false, Kind.Number, "Angle"),
    ];

    private static readonly string[] NotLevelNames = ["schedule", "workbook", "level", "from"];

    private static readonly string[] Millimetres = ["mm", "millimetre", "millimetres", "millimeter", "millimeters"];

    /// <summary>A cell as trimmed text.</summary>
    public static string CoerceText(string? value) => (value ?? string.Empty).Trim();

    /// <summary>
    /// A number, or a sentence saying why not. Blank is (null, null). Thousands separators
    /// and a trailing "mm" are tolerated, since real schedules contain both.
    /// </summary>
    public static (double? Value, string? Error) CoerceNumber(string? value)
    {
        var text = CoerceText(value);
        if (text.Length == 0)
        {
            return (null, null);
        }

        if (text is "TRUE" or "FALSE")
        {
            return (null, $"expected a number, found {(text == "TRUE" ? "True" : "False")}");
        }

        var cleaned = text.Replace(",", string.Empty, StringComparison.Ordinal).Replace(" ", string.Empty, StringComparison.Ordinal);
        foreach (var suffix in new[] { "mm", "MM", "Mm" })
        {
            if (cleaned.EndsWith(suffix, StringComparison.Ordinal))
            {
                cleaned = cleaned[..^suffix.Length];
                break;
            }
        }

        if (cleaned.Length > 0 && TryParsePythonFloat(cleaned, out var number))
        {
            return (number, null);
        }

        return (null, $"expected a number, found '{text}'");
    }

    /// <summary>A whole, positive-or-zero bar count: 12.0 reads, 12.5 is a typo and does not.</summary>
    public static (int? Value, string? Error) CoerceCount(string? value)
    {
        var (number, error) = CoerceNumber(value);
        if (error is not null || number is null)
        {
            return (null, error);
        }

        if (Math.Abs(number.Value - Math.Round(number.Value)) > 1e-9)
        {
            return (null, $"expected a whole number of bars, found {PythonFloat(number.Value)}");
        }

        return ((int)Math.Round(number.Value), null);
    }

    /// <summary>
    /// An arbitrary pad outline from <c>"0,0; 3000,0; 3000,2000; 0,2000"</c>, millimetres
    /// relative to the placement point. Blank is not an error. A closing point repeating the
    /// first is dropped: carrying it would sketch a zero-length line Revit refuses.
    /// </summary>
    public static (IReadOnlyList<Point2>? Points, string? Error) ParseOutline(string? value)
    {
        var text = CoerceText(value);
        if (text.Length == 0)
        {
            return (null, null);
        }

        var points = new List<Point2>();
        foreach (var raw in text.Replace("\n", ";", StringComparison.Ordinal).Split(';'))
        {
            var chunk = raw.Trim();
            if (chunk.Length == 0)
            {
                continue;
            }

            var parts = chunk.Split(',');
            if (parts.Length != 2)
            {
                return (null, $"outline point '{chunk}' is not an x,y pair");
            }

            var (x, xError) = CoerceNumber(parts[0]);
            var (y, yError) = CoerceNumber(parts[1]);
            if (xError is not null || yError is not null || x is null || y is null)
            {
                return (null, $"outline point '{chunk}' is not a pair of numbers");
            }

            points.Add(new Point2(x.Value, y.Value));
        }

        if (points.Count < 3)
        {
            return (null, $"an outline needs at least 3 points, found {points.Count}");
        }

        if (points.Count > 3 && points[0] == points[^1])
        {
            points.RemoveAt(points.Count - 1);
        }

        return (points, null);
    }

    /// <summary>
    /// Rows from delimited text. Tab wins when the first line has one (Revit's schedule
    /// export), otherwise comma. Quote-aware, because an Outline cell is full of commas.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<string>> SplitDelimited(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\r", "\n", StringComparison.Ordinal).Split('\n');
        var delimiter = lines[0].Contains('\t', StringComparison.Ordinal) ? '\t' : ',';
        var rows = new List<IReadOnlyList<string>>();
        foreach (var line in lines)
        {
            if (line.Trim().Length == 0)
            {
                rows.Add([]);
                continue;
            }

            var cells = new List<string>();
            var current = new StringBuilder();
            var quoted = false;
            for (var index = 0; index < line.Length; index++)
            {
                var ch = line[index];
                if (ch == '"')
                {
                    if (quoted && index + 1 < line.Length && line[index + 1] == '"')
                    {
                        current.Append('"');
                        index++;
                    }
                    else
                    {
                        quoted = !quoted;
                    }
                }
                else if (ch == delimiter && !quoted)
                {
                    cells.Add(current.ToString());
                    current.Clear();
                }
                else
                {
                    current.Append(ch);
                }
            }

            cells.Add(current.ToString());
            rows.Add(cells);
        }

        while (rows.Count > 0 && rows[^1].Count == 0)
        {
            rows.RemoveAt(rows.Count - 1);
        }

        return rows;
    }

    /// <summary>
    /// Sheets from one file holding several, separated by <c>#SHEET,NAME</c> rows. Rows before
    /// the first marker are ignored.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyList<string>>> SplitSheets(IEnumerable<IReadOnlyList<string>> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var sheets = new Dictionary<string, List<IReadOnlyList<string>>>(StringComparer.Ordinal);
        var order = new List<string>();
        string? current = null;
        foreach (var row in rows)
        {
            if (row.Count > 0 && string.Equals(CoerceText(row[0]), SheetMarker, StringComparison.OrdinalIgnoreCase))
            {
                var name = row.Count > 1 ? CoerceText(row[1]) : string.Empty;
                current = name.Length > 0 ? name : null;
                if (current is not null && !sheets.ContainsKey(current))
                {
                    sheets[current] = [];
                    order.Add(current);
                }

                continue;
            }

            if (current is not null)
            {
                sheets[current].Add(row);
            }
        }

        return order.ToDictionary(n => n, n => (IReadOnlyList<IReadOnlyList<string>>)sheets[n], StringComparer.Ordinal);
    }

    /// <summary>
    /// Bytes to text: UTF-8, then Windows-1252 (what Excel on a Western Windows writes), then
    /// Latin-1, which cannot fail. A leading byte-order mark is dropped.
    /// </summary>
    public static string DecodeText(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        try
        {
            var text = new UTF8Encoding(false, true).GetString(data);
            return text.Length > 0 && text[0] == '﻿' ? text[1..] : text;
        }
        catch (DecoderFallbackException)
        {
            // Not UTF-8; fall through to the single-byte encodings.
        }

        var cp1252 = CodePagesEncodingProvider.Instance.GetEncoding(1252, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
        if (cp1252 is not null)
        {
            try
            {
                return cp1252.GetString(data);
            }
            catch (DecoderFallbackException)
            {
                // Five byte values are undefined in cp1252; Latin-1 takes everything.
            }
        }

        return Encoding.Latin1.GetString(data);
    }

    /// <summary>Every sheet of a single delimited file.</summary>
    public static (IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyList<string>>> Grids, IReadOnlyList<ScheduleIssue> Issues) ReadTextFile(string path)
    {
        var issues = new List<ScheduleIssue>();
        string text;
        try
        {
            text = DecodeText(File.ReadAllBytes(path));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            issues.Add(ScheduleIssue.Error($"Could not read {path}: {error.Message}"));
            return (Empty, issues);
        }

        var sheets = SplitSheets(SplitDelimited(text));
        if (sheets.Count == 0)
        {
            issues.Add(ScheduleIssue.Error(
                $"This file holds one table, and a schedule needs several sheets. Either separate them with '{SheetMarker}' rows naming each sheet, or put one file per sheet in a folder and select the folder."));
        }

        return (sheets, issues);
    }

    /// <summary>
    /// A folder of delimited files, one sheet per file named after it. Files not named after
    /// a sheet are ignored (and counted), because a folder is somebody's working directory.
    /// </summary>
    public static (IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyList<string>>> Grids, IReadOnlyList<ScheduleIssue> Issues) ReadTextFolder(string path)
    {
        var issues = new List<ScheduleIssue>();
        string[] names;
        try
        {
            names = [.. Directory.GetFiles(path).Select(System.IO.Path.GetFileName).OfType<string>().OrderBy(n => n, StringComparer.Ordinal)];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            issues.Add(ScheduleIssue.Error($"Could not read the folder: {error.Message}"));
            return (Empty, issues);
        }

        var wanted = RcWorkbook.AllSheets.Select(ScheduleText.Fold).ToHashSet(StringComparer.Ordinal);
        var ignored = new List<string>();
        var grids = new Dictionary<string, IReadOnlyList<IReadOnlyList<string>>>(StringComparer.Ordinal);
        foreach (var name in names)
        {
            var extension = System.IO.Path.GetExtension(name).ToLowerInvariant();
            if (!TextExtensions.Contains(extension))
            {
                continue;
            }

            var stem = System.IO.Path.GetFileNameWithoutExtension(name);
            if (!wanted.Contains(ScheduleText.Fold(stem)))
            {
                ignored.Add(name);
                continue;
            }

            try
            {
                grids[stem] = SplitDelimited(DecodeText(File.ReadAllBytes(System.IO.Path.Combine(path, name))));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                issues.Add(ScheduleIssue.Error($"Could not read {name}: {error.Message}"));
            }
        }

        if (grids.Count == 0)
        {
            issues.Add(ScheduleIssue.Error($"No sheets found in {path}. Files have to be named after the sheet they hold — {string.Join(", ", RcWorkbook.AllSheets)}."));
        }
        else if (ignored.Count > 0)
        {
            issues.Add(ScheduleIssue.Info($"Ignored {ignored.Count} file(s) in the folder that are not named after a sheet: {string.Join(", ", ignored.Order(StringComparer.Ordinal).Take(5))}."));
        }

        return (grids, issues);
    }

    /// <summary>
    /// Every sheet of whatever <paramref name="path"/> names, raw. A folder or delimited text
    /// is read here; an Excel workbook through <paramref name="readWorkbook"/>. Legacy formats
    /// are refused with a Save As instruction.
    /// </summary>
    public static (IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyList<string>>> Grids, IReadOnlyList<ScheduleIssue> Issues) ReadGrids(
        string? path, Func<string, IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyList<string>>>> readWorkbook)
    {
        ArgumentNullException.ThrowIfNull(readWorkbook);
        var issues = new List<ScheduleIssue>();
        if (string.IsNullOrWhiteSpace(path))
        {
            issues.Add(ScheduleIssue.Error("No workbook selected."));
            return (Empty, issues);
        }

        if (Directory.Exists(path))
        {
            return ReadTextFolder(path);
        }

        var lowered = path.ToLowerInvariant();
        if (TextExtensions.Any(e => lowered.EndsWith(e, StringComparison.Ordinal)))
        {
            if (!File.Exists(path))
            {
                issues.Add(ScheduleIssue.Error($"File not found: {path}"));
                return (Empty, issues);
            }

            return ReadTextFile(path);
        }

        foreach (var extension in LegacyExtensions)
        {
            if (lowered.EndsWith(extension, StringComparison.Ordinal))
            {
                issues.Add(ScheduleIssue.Error($"{extension} files cannot be read. Open the file in Excel and use Save As to write a .xlsx, then load that."));
                return (Empty, issues);
            }
        }

        if (!ReadableExtensions.Any(e => lowered.EndsWith(e, StringComparison.Ordinal)))
        {
            issues.Add(ScheduleIssue.Error($"Expected an Excel workbook (.xlsx or .xlsm), or a folder of .csv / .tsv / .txt sheets. Got '{path}'."));
            return (Empty, issues);
        }

        if (!File.Exists(path))
        {
            issues.Add(ScheduleIssue.Error($"Workbook not found: {path}"));
            return (Empty, issues);
        }

#pragma warning disable CA1031 // A workbook that will not open is reported as a finding, whatever the reader threw.
        try
        {
            return (readWorkbook(path), issues);
        }
        catch (Exception error)
        {
            issues.Add(ScheduleIssue.Error($"Could not read the workbook: {error.Message}"));
            return (Empty, issues);
        }
#pragma warning restore CA1031
    }

    /// <summary>Index of the first row (within the first 12) carrying every required header, or null.</summary>
    internal static int? FindHeaderRow(IReadOnlyList<IReadOnlyList<string>> rows, IReadOnlyList<ColumnSpec> columns)
    {
        var required = columns.Where(c => c.Required).ToList();
        if (required.Count == 0)
        {
            return null;
        }

        var limit = Math.Min(rows.Count, MaxHeaderScanRows);
        for (var index = 0; index < limit; index++)
        {
            var folded = rows[index].Where(c => CoerceText(c).Length > 0).Select(ScheduleText.Fold).ToHashSet(StringComparer.Ordinal);
            var matched = required.Count(c => Names(c).Any(folded.Contains));
            if (matched == required.Select(c => ScheduleText.Fold(c.Header)).Distinct(StringComparer.Ordinal).Count())
            {
                return index;
            }
        }

        return null;
    }

    /// <summary>Folded key to text from a two-column cover sheet; the first value of a key wins.</summary>
    public static Dictionary<string, string> ReadKeyValueSheet(IReadOnlyList<IReadOnlyList<string>>? rows)
    {
        var metadata = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var row in rows ?? [])
        {
            if (row.Count < 2)
            {
                continue;
            }

            var key = ScheduleText.Fold(row[0]);
            var value = CoerceText(row[1]);
            if (key.Length > 0 && value.Length > 0)
            {
                metadata.TryAdd(key, value);
            }
        }

        return metadata;
    }

    /// <summary>
    /// Parses raw sheet grids. Structural problems only: a sheet absent, a column missing, a
    /// cell that is not a number. Every sheet is read whatever the mode; the mode decides
    /// only which absences are errors.
    /// </summary>
    public static (WorkbookData Data, IReadOnlyList<ScheduleIssue> Issues) ParseGrids(
        IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyList<string>>>? grids, string? path = null, RcMode mode = RcMode.CreateAll)
    {
        var issues = new List<ScheduleIssue>();
        var (matched, present) = MatchSheets(grids ?? Empty);
        var needed = RcWorkbook.RequiredSheets(mode);
        foreach (var canonical in needed)
        {
            if (!matched.ContainsKey(canonical))
            {
                issues.Add(ScheduleIssue.Error($"Required sheet '{canonical}' is missing from the workbook."));
            }
        }

        // The cover sheet wins where it says anything; a title block above a header is the fallback.
        var metadata = ReadKeyValueSheet(matched.GetValueOrDefault(RcWorkbook.SheetInfo));

        List<T> Sheet<T>(string canonical, ColumnSpec[] columns, Func<Dictionary<string, object?>, string, int, T> factory)
        {
            if (!matched.TryGetValue(canonical, out var rows))
            {
                return [];
            }

            var (objects, sheetMetadata) = ParseSheet(rows, columns, factory, canonical, issues);
            foreach (var (key, value) in sheetMetadata)
            {
                metadata.TryAdd(key, value);
            }

            return objects;
        }

        var footingTypes = Sheet(RcWorkbook.SheetFootingTypes, FootingTypeColumns, (v, s, r) => new FootingType
        {
            TypeMark = Str(v, "type_mark"), LengthMm = Num(v, "length_mm"), WidthMm = Num(v, "width_mm"),
            ThicknessMm = Num(v, "thickness_mm"), CoverTopMm = Num(v, "cover_top_mm"), CoverBottomMm = Num(v, "cover_bottom_mm"),
            CoverSideMm = Num(v, "cover_side_mm"), Concrete = Str(v, "concrete"), Comments = Str(v, "comments"), Sheet = s, SourceRow = r,
        });
        var columnTypes = Sheet(RcWorkbook.SheetColumnTypes, ColumnTypeColumns, (v, s, r) => new ColumnType
        {
            TypeMark = Str(v, "type_mark"), WidthMm = Num(v, "width_mm"), DepthMm = Num(v, "depth_mm"), CoverMm = Num(v, "cover_mm"),
            Concrete = Str(v, "concrete"), Comments = Str(v, "comments"), Sheet = s, SourceRow = r,
        });
        var footingRebar = Sheet(RcWorkbook.SheetFootingRebar, FootingRebarColumns, (v, s, r) => new FootingRebarRow
        {
            TypeMark = Str(v, "type_mark"), Layer = Str(v, "layer"), Direction = Str(v, "direction"), BarType = Str(v, "bar_type"),
            DiameterMm = Num(v, "diameter_mm"), Count = v.GetValueOrDefault("count") as int?, SpacingMm = Num(v, "spacing_mm"),
            ShapeCode = v.GetValueOrDefault("shape_code") as string, EndCoverMm = Num(v, "end_cover_mm"), Comments = Str(v, "comments"),
            Sheet = s, SourceRow = r,
        });
        var columnRebar = Sheet(RcWorkbook.SheetColumnRebar, ColumnRebarColumns, (v, s, r) => new ColumnRebarRow
        {
            TypeMark = Str(v, "type_mark"), BarRole = Str(v, "bar_role"), BarType = Str(v, "bar_type"), DiameterMm = Num(v, "diameter_mm"),
            Count = v.GetValueOrDefault("count") as int?, SpacingMm = Num(v, "spacing_mm"), ShapeCode = v.GetValueOrDefault("shape_code") as string,
            SpacingEndMm = Num(v, "spacing_end_mm"), ConfinementLengthMm = Num(v, "confinement_length_mm"), Comments = Str(v, "comments"),
            Sheet = s, SourceRow = r,
        });
        var footingPlacement = Sheet(RcWorkbook.SheetFootingPlacement, FootingPlacementColumns, (v, s, r) => new FootingPlacement
        {
            Mark = Str(v, "mark"), TypeMark = Str(v, "type_mark"), GridX = Str(v, "grid_x"), GridY = Str(v, "grid_y"),
            XMm = Num(v, "x_mm"), YMm = Num(v, "y_mm"), Level = Str(v, "level"), TopOffsetMm = Num(v, "top_offset_mm"),
            RotationDegrees = Num(v, "rotation_deg"), Outline = v.GetValueOrDefault("outline") as IReadOnlyList<Point2>, Sheet = s, SourceRow = r,
        });
        var columnPlacement = Sheet(RcWorkbook.SheetColumnPlacement, ColumnPlacementColumns, (v, s, r) => new ColumnPlacement
        {
            Mark = Str(v, "mark"), TypeMark = Str(v, "type_mark"), GridX = Str(v, "grid_x"), GridY = Str(v, "grid_y"),
            XMm = Num(v, "x_mm"), YMm = Num(v, "y_mm"), BaseLevel = Str(v, "base_level"), BaseOffsetMm = Num(v, "base_offset_mm"),
            TopLevel = Str(v, "top_level"), TopOffsetMm = Num(v, "top_offset_mm"), RotationDegrees = Num(v, "rotation_deg"), Sheet = s, SourceRow = r,
        });

        foreach (var canonical in RcWorkbook.PlacementSheets)
        {
            if (matched.ContainsKey(canonical) && !needed.Contains(canonical))
            {
                issues.Add(ScheduleIssue.Info($"Sheet '{canonical}' was read but is not used in this mode — the structure already exists, so it supplies its own geometry."));
            }
        }

        // The LEVELS sheet is read as written: the point of writing one is to say exactly
        // which level was meant.
        var levelMap = new List<KeyValuePair<string, string>>();
        foreach (var row in matched.GetValueOrDefault(RcWorkbook.SheetLevels) ?? [])
        {
            if (row.Count < 2)
            {
                continue;
            }

            var wanted = CoerceText(row[0]);
            var actual = CoerceText(row[1]);
            if (wanted.Length > 0 && actual.Length > 0 && !NotLevelNames.Contains(ScheduleText.Fold(wanted))
                && !levelMap.Any(p => p.Key == wanted))
            {
                levelMap.Add(new KeyValuePair<string, string>(wanted, actual));
            }
        }

        if (levelMap.Count > 0)
        {
            issues.Add(ScheduleIssue.Info($"The {RcWorkbook.SheetLevels} sheet maps {levelMap.Count} level name(s) onto the model's."));
        }

        var units = CheckUnits(metadata, issues);
        var data = new WorkbookData(path, units, footingTypes, columnTypes, footingRebar, columnRebar, footingPlacement, columnPlacement, metadata, levelMap, present);
        return (data, issues);
    }

    /// <summary>
    /// Reads and parses in one step: what the window calls. Parsing is skipped when the file
    /// could not be opened at all, so the user gets the one message that matters.
    /// </summary>
    public static (WorkbookData Data, IReadOnlyList<ScheduleIssue> Issues) Load(
        string? path, RcMode mode, Func<string, IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyList<string>>>> readWorkbook)
    {
        var (grids, issues) = ReadGrids(path, readWorkbook);
        if (ScheduleIssues.HasErrors(issues))
        {
            return (new WorkbookData(path), issues);
        }

        var (data, parseIssues) = ParseGrids(grids, path, mode);
        return (data, [.. issues, .. parseIssues]);
    }

    private static readonly IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyList<string>>> Empty =
        new Dictionary<string, IReadOnlyList<IReadOnlyList<string>>>(StringComparer.Ordinal);

    private static IEnumerable<string> Names(ColumnSpec spec) => new[] { spec.Header }.Concat(spec.Aliases).Select(ScheduleText.Fold);

    private static string Str(Dictionary<string, object?> values, string key) => values.GetValueOrDefault(key) as string ?? string.Empty;

    private static double? Num(Dictionary<string, object?> values, string key) => values.GetValueOrDefault(key) as double?;

    private static bool IsBlank(IReadOnlyList<string> row) => row.All(c => CoerceText(c).Length == 0);

    private static (List<T> Objects, Dictionary<string, string> Metadata) ParseSheet<T>(
        IReadOnlyList<IReadOnlyList<string>> rows, ColumnSpec[] columns, Func<Dictionary<string, object?>, string, int, T> factory, string sheet, List<ScheduleIssue> issues)
    {
        if (rows.Count == 0 || rows.All(IsBlank))
        {
            issues.Add(ScheduleIssue.Error("Sheet is empty. If the schedule is built from formulas, open it in Excel and save it once so the values are stored.", sheet));
            return ([], []);
        }

        var headerIndex = FindHeaderRow(rows, columns);
        if (headerIndex is null)
        {
            issues.Add(ScheduleIssue.Error($"No header row found in the first {MaxHeaderScanRows} rows. Expected columns: {string.Join(", ", columns.Where(c => c.Required).Select(c => c.Header))}.", sheet));
            return ([], []);
        }

        // A title block is two columns wide in practice: a label and a value. It is how
        // UNITS | mm reaches the validator.
        var metadata = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var index = 0; index < Math.Min(headerIndex.Value, rows.Count); index++)
        {
            var row = rows[index];
            if (row.Count < 2)
            {
                continue;
            }

            var key = ScheduleText.Fold(row[0]);
            var value = CoerceText(row[1]);
            if (key.Length > 0 && value.Length > 0)
            {
                metadata[key] = value;
            }
        }

        var (mapping, complete) = ColumnIndexMap(rows[headerIndex.Value], columns, sheet, issues);
        if (!complete)
        {
            return ([], metadata);
        }

        var objects = new List<T>();
        for (var offset = 0; offset < rows.Count - headerIndex.Value - 1; offset++)
        {
            var row = rows[headerIndex.Value + 1 + offset];
            var rowNumber = headerIndex.Value + offset + 2;
            if (IsBlank(row))
            {
                continue;
            }

            var values = ReadRow(row, mapping, columns, sheet, rowNumber, issues);
            if (values.GetValueOrDefault(columns[0].Attr) is not string { Length: > 0 })
            {
                issues.Add(ScheduleIssue.Warning($"Row ignored: no {columns[0].Header}.", sheet, rowNumber));
                continue;
            }

            objects.Add(factory(values, sheet, rowNumber));
        }

        return (objects, metadata);
    }

    private static (Dictionary<string, int> Mapping, bool Complete) ColumnIndexMap(IReadOnlyList<string> header, ColumnSpec[] columns, string sheet, List<ScheduleIssue> issues)
    {
        // First occurrence wins: a stray repeated header should read its leftmost real column.
        var folded = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var index = 0; index < header.Count; index++)
        {
            var key = ScheduleText.Fold(header[index]);
            if (key.Length > 0)
            {
                folded.TryAdd(key, index);
            }
        }

        var mapping = new Dictionary<string, int>(StringComparer.Ordinal);
        var complete = true;
        foreach (var column in columns)
        {
            var found = Names(column).Where(folded.ContainsKey).Select(n => (int?)folded[n]).FirstOrDefault();
            if (found is not null)
            {
                mapping[column.Attr] = found.Value;
            }
            else if (column.Required)
            {
                complete = false;
                issues.Add(ScheduleIssue.Error($"Required column '{column.Header}' is missing.", sheet));
            }
        }

        return (mapping, complete);
    }

    private static Dictionary<string, object?> ReadRow(IReadOnlyList<string> row, Dictionary<string, int> mapping, ColumnSpec[] columns, string sheet, int rowNumber, List<ScheduleIssue> issues)
    {
        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var column in columns)
        {
            var raw = mapping.TryGetValue(column.Attr, out var index) ? SheetValues.Cell(row, index) : null;
            switch (column.Kind)
            {
                case Kind.Text:
                    values[column.Attr] = CoerceText(raw);
                    break;
                case Kind.Outline:
                    var (points, outlineError) = ParseOutline(raw);
                    if (outlineError is not null)
                    {
                        issues.Add(ScheduleIssue.Error(outlineError, sheet, rowNumber, column.Header));
                    }

                    values[column.Attr] = points;
                    break;
                case Kind.Shape:
                    var code = RcStandards.NormaliseShapeCode(raw);
                    if (code is null && CoerceText(raw).Length > 0)
                    {
                        issues.Add(ScheduleIssue.Error($"'{CoerceText(raw)}' is not a shape code.", sheet, rowNumber, column.Header));
                    }

                    values[column.Attr] = code;
                    break;
                case Kind.Count:
                    var (count, countError) = CoerceCount(raw);
                    if (countError is not null)
                    {
                        issues.Add(ScheduleIssue.Error(countError, sheet, rowNumber, column.Header));
                    }

                    values[column.Attr] = count;
                    break;
                default:
                    var (number, numberError) = CoerceNumber(raw);
                    if (numberError is not null)
                    {
                        issues.Add(ScheduleIssue.Error(numberError, sheet, rowNumber, column.Header));
                    }

                    values[column.Attr] = number;
                    break;
            }
        }

        return values;
    }

    private static (Dictionary<string, IReadOnlyList<IReadOnlyList<string>>> Matched, List<string> Present) MatchSheets(
        IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyList<string>>> grids)
    {
        var folded = new Dictionary<string, IReadOnlyList<IReadOnlyList<string>>>(StringComparer.Ordinal);
        foreach (var (name, rows) in grids)
        {
            folded.TryAdd(ScheduleText.Fold(name), rows);
        }

        var matched = new Dictionary<string, IReadOnlyList<IReadOnlyList<string>>>(StringComparer.Ordinal);
        var present = new List<string>();
        foreach (var canonical in RcWorkbook.AllSheets)
        {
            var aliases = canonical == RcWorkbook.SheetInfo ? RcWorkbook.InfoSheetAliases
                : canonical == RcWorkbook.SheetLevels ? RcWorkbook.LevelsSheetAliases
                : [canonical];
            foreach (var alias in aliases)
            {
                if (folded.TryGetValue(ScheduleText.Fold(alias), out var rows))
                {
                    matched[canonical] = rows;
                    present.Add(canonical);
                    break;
                }
            }
        }

        return (matched, present);
    }

    private static string CheckUnits(Dictionary<string, string> metadata, List<ScheduleIssue> issues)
    {
        string? declared = null;
        foreach (var key in new[] { "units", "unit" })
        {
            if (metadata.TryGetValue(key, out var value))
            {
                declared = value;
                break;
            }
        }

        if (declared is null)
        {
            issues.Add(ScheduleIssue.Warning($"No UNITS declared in the workbook. Reading every length as millimetres. Add an {RcWorkbook.SheetInfo} sheet with a 'UNITS | mm' row to confirm it."));
            return "mm";
        }

        if (Millimetres.Contains(ScheduleText.Fold(declared)))
        {
            return "mm";
        }

        issues.Add(ScheduleIssue.Error($"Workbook declares UNITS as '{declared}'. Only millimetres are supported — convert the schedule to mm and declare 'mm'."));
        return declared;
    }

    // Python's float() accepts "1e3", "inf", "+5", ".5" and rejects "5." only in odd cases;
    // invariant Float parsing covers what a schedule contains.
    private static bool TryParsePythonFloat(string text, out double value) =>
        double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value);

    private static string PythonFloat(double value)
    {
        var text = value.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        return text.Contains('.', StringComparison.Ordinal) || text.Contains('E', StringComparison.Ordinal) ? text : text + ".0";
    }
}
