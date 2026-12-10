using System.Globalization;

namespace AnonGee.Core.Tables;

/// <summary>
/// A column a tool expects in an imported table, with the header texts people actually write
/// for it ("Sheet Number", "Number", "No.").
/// </summary>
/// <param name="Key">The tool's own name for the column; rows are read by this key.</param>
/// <param name="Required">When true, a table without this column is refused with a clear message.</param>
/// <param name="Aliases">Accepted header texts. The key itself is always accepted too.</param>
public sealed record TableColumn(string Key, bool Required, IReadOnlyList<string> Aliases)
{
    /// <summary>A column that must be present.</summary>
    public static TableColumn RequiredColumn(string key, params string[] aliases) => new(key, true, aliases);

    /// <summary>A column that may be left out.</summary>
    public static TableColumn OptionalColumn(string key, params string[] aliases) => new(key, false, aliases);

    /// <summary>Every header text that maps to this column, key first.</summary>
    public IEnumerable<string> Names => Aliases.Prepend(Key);
}

/// <summary>Thrown when a table has no header row with the required columns.</summary>
public sealed class TableFormatException : FormatException
{
    /// <summary>Creates the exception with the standard message.</summary>
    public TableFormatException()
        : base("The table has no header row.")
    {
    }

    /// <summary>Creates the exception with a custom message.</summary>
    public TableFormatException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with a custom message and inner exception.</summary>
    public TableFormatException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>One data row of a <see cref="HeaderedTable"/>.</summary>
public sealed class TableRow
{
    private readonly IReadOnlyDictionary<string, string> _known;

    internal TableRow(int sourceRow, IReadOnlyDictionary<string, string> known, IReadOnlyList<KeyValuePair<string, string>> extra)
    {
        SourceRow = sourceRow;
        _known = known;
        Extra = extra;
    }

    /// <summary>The row's number in the source (1-based, as Excel shows it), for messages.</summary>
    public int SourceRow { get; }

    /// <summary>
    /// The cells under headers that matched no <see cref="TableColumn"/>, in column order, as
    /// (header text, cell text). Blank cells are included so a tool can clear a value on purpose.
    /// </summary>
    public IReadOnlyList<KeyValuePair<string, string>> Extra { get; }

    /// <summary>The trimmed text under column <paramref name="key"/>; empty when the table has no such column.</summary>
    public string this[string key] => _known.TryGetValue(key, out var value) ? value : string.Empty;
}

/// <summary>
/// A text grid (for example a worksheet from <c>AnonGee.Excel.WorkbookReader</c>) read by column
/// name instead of by position, so users can reorder, rename within the aliases, and add columns.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>The header row is the first of the top <see cref="HeaderSearchDepth"/> rows that holds
/// every required column, so a title or notes above the table are fine.</item>
/// <item>Header matching ignores case, spaces, underscores, dots and hyphens:
/// "Sheet_Number", "sheet number" and "SheetNumber" are the same.</item>
/// <item>Blank rows are skipped. A repeated header keeps its first column; later ones are
/// reported in <see cref="Warnings"/> and ignored.</item>
/// </list>
/// Pure and Revit-free; Parameter Sync and Sheet Manager share it.
/// </remarks>
public sealed class HeaderedTable
{
    /// <summary>How many top rows are searched for the header row.</summary>
    public const int HeaderSearchDepth = 20;

    private readonly IReadOnlySet<string> _presentKeys;

    private HeaderedTable(int headerRow, IReadOnlyList<string> headers, IReadOnlyList<string> extraHeaders,
        IReadOnlyList<TableRow> rows, IReadOnlyList<string> warnings, IReadOnlySet<string> presentKeys)
    {
        HeaderRow = headerRow;
        Headers = headers;
        ExtraHeaders = extraHeaders;
        Rows = rows;
        Warnings = warnings;
        _presentKeys = presentKeys;
    }

    /// <summary>The header row's number in the source (1-based).</summary>
    public int HeaderRow { get; }

    /// <summary>The header row as written.</summary>
    public IReadOnlyList<string> Headers { get; }

    /// <summary>Headers that matched no known column, in column order (the keys of <see cref="TableRow.Extra"/>).</summary>
    public IReadOnlyList<string> ExtraHeaders { get; }

    /// <summary>Data rows below the header, blank rows left out.</summary>
    public IReadOnlyList<TableRow> Rows { get; }

    /// <summary>Things the reader ignored and the user should know about (repeated headers).</summary>
    public IReadOnlyList<string> Warnings { get; }

    /// <summary>True when the table has a column for <paramref name="key"/>.</summary>
    public bool Has(string key) => _presentKeys.Contains(key);

    /// <summary>Reads <paramref name="grid"/> against the expected <paramref name="columns"/>.</summary>
    /// <exception cref="TableFormatException">No row near the top holds every required column.</exception>
    public static HeaderedTable Parse(IReadOnlyList<IReadOnlyList<string>> grid, IReadOnlyList<TableColumn> columns)
    {
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(columns);

        var lookup = BuildLookup(columns);
        var required = columns.Where(c => c.Required).Select(c => c.Key).ToList();

        for (var r = 0; r < Math.Min(grid.Count, HeaderSearchDepth); r++)
        {
            var row = grid[r];
            if (row.All(string.IsNullOrWhiteSpace))
            {
                continue;
            }

            var keys = row.Select(cell => lookup.GetValueOrDefault(Normalize(cell))).ToList();
            if (required.All(k => keys.Contains(k)))
            {
                return Build(grid, r, keys);
            }
        }

        var names = string.Join(", ", columns.Where(c => c.Required).Select(c => $"\"{c.Key}\""));
        throw new TableFormatException(string.Create(CultureInfo.InvariantCulture,
            $"No header row with the columns {names} was found in the first {HeaderSearchDepth} rows. Add a header row and try again."));
    }

    /// <summary>Header text reduced for matching: lower case, no spaces, underscores, dots or hyphens.</summary>
    public static string Normalize(string? header) =>
        new((header ?? string.Empty).Where(c => !char.IsWhiteSpace(c) && c is not ('_' or '.' or '-')).Select(char.ToLowerInvariant).ToArray());

    private static Dictionary<string, string> BuildLookup(IReadOnlyList<TableColumn> columns)
    {
        var lookup = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var column in columns)
        {
            foreach (var name in column.Names)
            {
                var key = Normalize(name);
                if (key.Length > 0 && !lookup.TryAdd(key, column.Key) && lookup[key] != column.Key)
                {
                    throw new ArgumentException($"Header \"{name}\" is claimed by both \"{lookup[key]}\" and \"{column.Key}\".", nameof(columns));
                }
            }
        }

        return lookup;
    }

    private static HeaderedTable Build(IReadOnlyList<IReadOnlyList<string>> grid, int headerIndex, List<string?> keys)
    {
        var header = grid[headerIndex];
        var warnings = new List<string>();
        var knownColumns = new Dictionary<string, int>(StringComparer.Ordinal);
        var extraColumns = new List<(int Index, string Header)>();
        var seenExtra = new HashSet<string>(StringComparer.Ordinal);

        for (var c = 0; c < header.Count; c++)
        {
            var text = (header[c] ?? string.Empty).Trim();
            if (text.Length == 0)
            {
                continue; // Unlabelled columns are notes, not data.
            }

            var key = keys[c];
            var duplicate = key is not null ? !knownColumns.TryAdd(key, c) : !seenExtra.Add(Normalize(text));
            if (duplicate)
            {
                warnings.Add(string.Create(CultureInfo.InvariantCulture,
                    $"Column {ColumnLetter(c)} repeats the header \"{text}\" and is ignored."));
            }
            else if (key is null)
            {
                extraColumns.Add((c, text));
            }
        }

        var rows = new List<TableRow>();
        for (var r = headerIndex + 1; r < grid.Count; r++)
        {
            var cells = grid[r];
            if (cells.All(string.IsNullOrWhiteSpace))
            {
                continue;
            }

            var known = knownColumns.ToDictionary(k => k.Key, k => Cell(cells, k.Value), StringComparer.Ordinal);
            var extra = extraColumns.Select(e => new KeyValuePair<string, string>(e.Header, Cell(cells, e.Index))).ToList();
            rows.Add(new TableRow(r + 1, known, extra));
        }

        return new HeaderedTable(headerIndex + 1, header.ToList(), extraColumns.Select(e => e.Header).ToList(), rows, warnings,
            knownColumns.Keys.ToHashSet(StringComparer.Ordinal));
    }

    private static string Cell(IReadOnlyList<string> cells, int index) =>
        index < cells.Count ? (cells[index] ?? string.Empty).Trim() : string.Empty;

    /// <summary>Excel's letter for a 0-based column index (0 = A, 26 = AA).</summary>
    public static string ColumnLetter(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        var letters = string.Empty;
        for (var n = index + 1; n > 0; n = (n - 1) / 26)
        {
            letters = (char)('A' + ((n - 1) % 26)) + letters;
        }

        return letters;
    }
}
