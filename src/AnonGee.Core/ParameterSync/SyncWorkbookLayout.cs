using System.Globalization;

namespace AnonGee.Core.ParameterSync;

/// <summary>A sheet as plain data, before the Excel layer writes it.</summary>
/// <param name="Name">Sheet name.</param>
/// <param name="Headers">Header row.</param>
/// <param name="Rows">Body rows; numbers stay numbers.</param>
/// <param name="ReadOnlyColumns">0-based columns that import ignores; shaded so people see it.</param>
/// <param name="Hidden">True for the bookkeeping sheets people never edit.</param>
public sealed record SyncSheet(string Name, IReadOnlyList<string> Headers, IReadOnlyList<IReadOnlyList<object?>> Rows, IReadOnlyList<int> ReadOnlyColumns, bool Hidden);

/// <summary>A parameter column found in an imported sheet.</summary>
/// <param name="SheetColumn">0-based column in the sheet.</param>
/// <param name="Header">The header text.</param>
/// <param name="Name">The parameter name.</param>
/// <param name="IsType">True or false when the workbook says; null for a hand-made header (instance first, then type).</param>
/// <param name="UnitTypeId">The unit the sheet's numbers are in (from the export), else empty for the project unit.</param>
public sealed record SyncImportColumn(int SheetColumn, string Header, string Name, bool? IsType, string UnitTypeId);

/// <summary>One element row of an imported sheet.</summary>
/// <param name="SheetRow">1-based row in Excel, for messages.</param>
/// <param name="UniqueId">The key; empty in a hand-made sheet that has only element ids.</param>
/// <param name="ElementId">Element id, used only when there is no UniqueId.</param>
/// <param name="Values">Cell text per <see cref="SyncImport.Columns"/> entry.</param>
/// <param name="Baseline">The value at export time per column (null where unknown), or null for a sheet without a baseline.</param>
public sealed record SyncImportRow(int SheetRow, string UniqueId, long? ElementId, IReadOnlyList<string> Values, IReadOnlyList<string?>? Baseline);

/// <summary>An edited workbook, read back.</summary>
/// <param name="Source">What was exported, when the workbook says.</param>
/// <param name="ModelTitle">The model it was exported from, when the workbook says.</param>
/// <param name="ExportedUtc">When it was exported, when the workbook says.</param>
/// <param name="SheetName">The sheet the rows came from.</param>
/// <param name="Columns">Parameter columns.</param>
/// <param name="Rows">Element rows.</param>
/// <param name="Warnings">Things people should know: skipped rows, repeated headers, no baseline.</param>
public sealed record SyncImport(
    SyncSource? Source,
    string ModelTitle,
    DateTime? ExportedUtc,
    string SheetName,
    IReadOnlyList<SyncImportColumn> Columns,
    IReadOnlyList<SyncImportRow> Rows,
    IReadOnlyList<string> Warnings)
{
    /// <summary>True when the workbook carries the values at export time, so model edits made since can be told apart.</summary>
    public bool HasBaseline => Rows.Any(r => r.Baseline is not null);
}

/// <summary>A workbook that cannot be imported.</summary>
public sealed class SyncFormatException : FormatException
{
    /// <summary>Creates the exception.</summary>
    public SyncFormatException()
    {
    }

    /// <summary>Creates the exception with a message people can act on.</summary>
    public SyncFormatException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with a message and its cause.</summary>
    public SyncFormatException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// The Parameter Sync workbook: one editable sheet, plus two hidden sheets that make the
/// round trip safe.
/// </summary>
/// <remarks>
/// <para>
/// The editable sheet starts with four read-only columns (UniqueId, ElementId, Category,
/// Family and Type), then one column per parameter. Rows are matched back by UniqueId, which
/// unlike ElementId stays the same across saves, worksharing and Save As.
/// </para>
/// <para>
/// <see cref="MetadataSheet"/> records the model, the source and each column's parameter,
/// scope, value type and unit, so a renamed header or a changed project unit is still read
/// correctly. <see cref="BaselineSheet"/> keeps every value as exported: on import a cell that
/// differs from the baseline is an edit, and a model value that differs from it was changed
/// in Revit since the export (a conflict, not silently overwritten).
/// </para>
/// <para>
/// A hand-made sheet works too: a header row with UniqueId or ElementId and parameter names.
/// Without a baseline every difference from the model counts as an edit.
/// </para>
/// <para>Format version 1. A reader refuses a newer major format instead of guessing.</para>
/// </remarks>
public static class SyncWorkbookLayout
{
    /// <summary>Layout version written to the metadata sheet.</summary>
    public const int FormatVersion = 1;

    /// <summary>Hidden sheet describing the export.</summary>
    public const string MetadataSheet = "AnonGee Sync";

    /// <summary>Hidden sheet with the values as exported.</summary>
    public const string BaselineSheet = "AnonGee Baseline";

    /// <summary>Key column.</summary>
    public const string UniqueIdHeader = "UniqueId";

    /// <summary>Element id column.</summary>
    public const string ElementIdHeader = "ElementId";

    /// <summary>Category column (reference).</summary>
    public const string CategoryHeader = "Category";

    /// <summary>Family and type column (reference).</summary>
    public const string LabelHeader = "Family and Type";

    private const string MetaTitle = "AnonGee Parameter Sync";
    private const string MetaModel = "Model";
    private const string MetaSourceKind = "Source type";
    private const string MetaSource = "Source";
    private const string MetaSourceId = "Source id";
    private const string MetaExported = "Exported (UTC)";
    private const string MetaColumnsHeader = "Header";

    private static readonly string[] FixedHeaders = [UniqueIdHeader, ElementIdHeader, CategoryHeader, LabelHeader];

    /// <summary>The three sheets of an export: editable data first, then the hidden metadata and baseline.</summary>
    public static IReadOnlyList<SyncSheet> ToSheets(SyncTable table, DateTime exportedUtc)
    {
        ArgumentNullException.ThrowIfNull(table);
        var columns = table.Columns;
        var headers = FixedHeaders.Concat(columns.Select(c => c.Header)).ToList();
        var readOnly = Enumerable.Range(0, FixedHeaders.Length)
            .Concat(columns.Select((c, i) => (c, i)).Where(x => x.c.IsReadOnly).Select(x => FixedHeaders.Length + x.i))
            .ToList();

        var data = table.Rows.Select(r => (IReadOnlyList<object?>)new object?[] { r.UniqueId, r.ElementId, r.Category, r.Label }
            .Concat(r.Cells.Select(c => SyncValues.ToCell(c.Value)))
            .ToList()).ToList();

        var meta = new List<IReadOnlyList<object?>>
        {
            Row(MetaModel, table.ModelTitle),
            Row(MetaSourceKind, table.Source.Kind.ToString()),
            Row(MetaSource, table.Source.Name),
            Row(MetaSourceId, table.Source.Id),
            Row(MetaExported, exportedUtc.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture)),
            Row(),
            Row(MetaColumnsHeader, "Parameter", "Type parameter", "Value type", "Read only", "Unit", "Unit id"),
        };
        meta.AddRange(columns.Select(c => Row(c.Header, c.Name, c.IsType ? "Yes" : "No", c.Kind.ToString(), c.IsReadOnly ? "Yes" : "No", c.Unit, c.UnitTypeId)));

        // Text, not numbers: the baseline is compared as text and must not be reformatted by Excel.
        var baseline = table.Rows.Select(r => (IReadOnlyList<object?>)new object?[] { r.UniqueId }
            .Concat(r.Cells.Select(c => (object?)SyncValues.Format(SyncValues.ToCell(c.Value))))
            .ToList()).ToList();

        var name = string.IsNullOrWhiteSpace(table.Source.Name) ? "Parameters" : table.Source.Name;
        return
        [
            new SyncSheet(name, headers, data, readOnly, Hidden: false),
            new SyncSheet(MetadataSheet, [MetaTitle, FormatVersion.ToString(CultureInfo.InvariantCulture)], meta, [], Hidden: true),
            new SyncSheet(BaselineSheet, [UniqueIdHeader, .. columns.Select(c => c.Header)], baseline, [], Hidden: true),
        ];
    }

    /// <summary>Reads a workbook's sheets (as text grids, the way <c>WorkbookReader.ReadAll</c> gives them).</summary>
    /// <exception cref="SyncFormatException">No sheet has a UniqueId or ElementId column, or the format is newer than this version reads.</exception>
    public static SyncImport Parse(IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyList<string>>> sheets)
    {
        ArgumentNullException.ThrowIfNull(sheets);
        var warnings = new List<string>();
        var meta = Find(sheets, MetadataSheet);
        var (source, model, exported) = meta is null ? (null, string.Empty, (DateTime?)null) : ReadHeader(meta);
        var definitions = meta is null ? new Dictionary<string, MetaColumn>(StringComparer.OrdinalIgnoreCase) : ReadMetadata(meta);

        var candidates = sheets
            .Where(s => !IsBookkeeping(s.Key) && s.Value.Count > 0 && (HeaderIndex(s.Value[0], UniqueIdHeader) >= 0 || HeaderIndex(s.Value[0], ElementIdHeader) >= 0))
            .ToList();
        if (candidates.Count == 0)
        {
            throw new SyncFormatException("No sheet has a UniqueId or ElementId column in its first row. Export from Parameter Sync first, or add one of these columns.");
        }

        if (candidates.Count > 1)
        {
            warnings.Add($"Several sheets have element ids; only '{candidates[0].Key}' was read.");
        }

        var (sheetName, grid) = (candidates[0].Key, candidates[0].Value);
        var header = grid[0];
        var uidColumn = HeaderIndex(header, UniqueIdHeader);
        var idColumn = HeaderIndex(header, ElementIdHeader);

        var columns = new List<SyncImportColumn>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var c = 0; c < header.Count; c++)
        {
            var text = header[c].Trim();
            if (text.Length == 0 || FixedHeaders.Contains(text, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!seen.Add(text))
            {
                warnings.Add($"Column '{text}' appears more than once; only the first is read.");
                continue;
            }

            if (definitions.TryGetValue(text, out var known))
            {
                columns.Add(new SyncImportColumn(c, text, known.Name, known.IsType, known.UnitTypeId));
            }
            else
            {
                var (name, isType, _) = SyncKeys.ParseHeader(text);
                columns.Add(new SyncImportColumn(c, text, name, isType, string.Empty));
            }
        }

        var baseline = ReadBaseline(Find(sheets, BaselineSheet));
        if (baseline is null)
        {
            warnings.Add("The workbook has no record of the exported values, so every difference from the model counts as an edit.");
        }

        var rows = new List<SyncImportRow>();
        var keys = new HashSet<string>(StringComparer.Ordinal);
        for (var r = 1; r < grid.Count; r++)
        {
            var cells = grid[r];
            if (cells.All(string.IsNullOrWhiteSpace))
            {
                continue;
            }

            var uid = Cell(cells, uidColumn);
            long? id = long.TryParse(Cell(cells, idColumn), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
            if (uid.Length == 0 && id is null)
            {
                warnings.Add($"Row {r + 1} has no UniqueId or ElementId and was skipped.");
                continue;
            }

            if (!keys.Add(uid.Length > 0 ? uid : "#" + id))
            {
                warnings.Add($"Row {r + 1} repeats an element of an earlier row and was skipped.");
                continue;
            }

            IReadOnlyList<string?>? before = null;
            if (baseline is not null && uid.Length > 0 && baseline.TryGetValue(uid, out var values))
            {
                before = columns.Select(c => values.TryGetValue(c.Header, out var v) ? v : null).ToList();
            }

            rows.Add(new SyncImportRow(r + 1, uid, id, columns.Select(c => Cell(cells, c.SheetColumn)).ToList(), before));
        }

        return new SyncImport(source, model, exported, sheetName, columns, rows, warnings);
    }

    private static object?[] Row(params object?[] cells) => cells;

    private static bool IsBookkeeping(string sheet) =>
        sheet.Equals(MetadataSheet, StringComparison.OrdinalIgnoreCase) || sheet.Equals(BaselineSheet, StringComparison.OrdinalIgnoreCase);

    private static IReadOnlyList<IReadOnlyList<string>>? Find(IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyList<string>>> sheets, string name) =>
        sheets.FirstOrDefault(s => s.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).Value;

    private static string Cell(IReadOnlyList<string> row, int column) =>
        column >= 0 && column < row.Count ? (row[column] ?? string.Empty).Trim() : string.Empty;

    private static int HeaderIndex(IReadOnlyList<string> header, string name)
    {
        for (var c = 0; c < header.Count; c++)
        {
            if (string.Equals(header[c]?.Trim(), name, StringComparison.OrdinalIgnoreCase))
            {
                return c;
            }
        }

        return -1;
    }

    private static (SyncSource? Source, string Model, DateTime? Exported) ReadHeader(IReadOnlyList<IReadOnlyList<string>> meta)
    {
        if (meta.Count > 0 && int.TryParse(Cell(meta[0], 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out var version) && version > FormatVersion)
        {
            throw new SyncFormatException($"This workbook was written by a newer AnonGee (sync format {version}). Update the add-in to import it.");
        }

        var values = meta.Where(r => r.Count >= 2).GroupBy(r => Cell(r, 0), StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => Cell(g.First(), 1), StringComparer.OrdinalIgnoreCase);
        string Value(string key) => values.TryGetValue(key, out var v) ? v : string.Empty;

        SyncSource? source = Enum.TryParse<SyncSourceKind>(Value(MetaSourceKind), out var kind)
            ? new SyncSource(kind, long.TryParse(Value(MetaSourceId), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) ? id : -1, Value(MetaSource))
            : null;
        DateTime? exported = DateTime.TryParse(Value(MetaExported), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var when) ? when : null;
        return (source, Value(MetaModel), exported);
    }

    private static Dictionary<string, MetaColumn> ReadMetadata(IReadOnlyList<IReadOnlyList<string>> meta)
    {
        var result = new Dictionary<string, MetaColumn>(StringComparer.OrdinalIgnoreCase);
        var start = -1;
        for (var r = 0; r < meta.Count; r++)
        {
            if (Cell(meta[r], 0) == MetaColumnsHeader && Cell(meta[r], 1) == "Parameter")
            {
                start = r + 1;
                break;
            }
        }

        if (start < 0)
        {
            return result;
        }

        for (var r = start; r < meta.Count; r++)
        {
            var header = Cell(meta[r], 0);
            var name = Cell(meta[r], 1);
            if (header.Length == 0 || name.Length == 0)
            {
                continue;
            }

            result.TryAdd(header, new MetaColumn(name, Cell(meta[r], 2).Equals("Yes", StringComparison.OrdinalIgnoreCase), Cell(meta[r], 6)));
        }

        return result;
    }

    private static Dictionary<string, Dictionary<string, string>>? ReadBaseline(IReadOnlyList<IReadOnlyList<string>>? sheet)
    {
        if (sheet is null || sheet.Count == 0)
        {
            return null;
        }

        var header = sheet[0];
        var key = HeaderIndex(header, UniqueIdHeader);
        if (key < 0)
        {
            return null;
        }

        var result = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        for (var r = 1; r < sheet.Count; r++)
        {
            var uid = Cell(sheet[r], key);
            if (uid.Length == 0)
            {
                continue;
            }

            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var c = 0; c < header.Count; c++)
            {
                if (c != key && header[c].Trim().Length > 0)
                {
                    values.TryAdd(header[c].Trim(), Cell(sheet[r], c));
                }
            }

            result.TryAdd(uid, values);
        }

        return result;
    }

    private sealed record MetaColumn(string Name, bool IsType, string UnitTypeId);
}
