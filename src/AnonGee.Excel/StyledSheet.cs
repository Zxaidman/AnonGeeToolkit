using System.Globalization;

namespace AnonGee.Excel;

/// <summary>Horizontal alignment of a cell.</summary>
public enum CellAlign
{
    /// <summary>Left.</summary>
    Left,

    /// <summary>Centre.</summary>
    Center,

    /// <summary>Right.</summary>
    Right,
}

/// <summary>Cell border on all four sides.</summary>
public enum CellBorder
{
    /// <summary>No border.</summary>
    None,

    /// <summary>Thin line.</summary>
    Thin,

    /// <summary>Medium line.</summary>
    Medium,
}

/// <summary>How one cell looks. Colours are hex RGB ("1F2328"); null leaves Excel's default.</summary>
public sealed record CellStyle
{
    /// <summary>Plain Calibri 10, left aligned.</summary>
    public static CellStyle Default { get; } = new();

    /// <summary>Bold text.</summary>
    public bool Bold { get; init; }

    /// <summary>Italic text.</summary>
    public bool Italic { get; init; }

    /// <summary>Font size in points.</summary>
    public double FontSize { get; init; } = 10;

    /// <summary>Font colour, hex RGB.</summary>
    public string? FontColor { get; init; }

    /// <summary>Solid fill colour, hex RGB.</summary>
    public string? Fill { get; init; }

    /// <summary>Horizontal alignment (vertical is always centred).</summary>
    public CellAlign Align { get; init; } = CellAlign.Left;

    /// <summary>Wrap long text.</summary>
    public bool Wrap { get; init; }

    /// <summary>Excel number format, for example "#,##0.000".</summary>
    public string? NumberFormat { get; init; }

    /// <summary>Border on all sides.</summary>
    public CellBorder Border { get; init; }

    /// <summary>Border colour, hex RGB.</summary>
    public string? BorderColor { get; init; }
}

/// <summary>One cell of a <see cref="StyledSheet"/>: a value or a formula, and its style.</summary>
/// <param name="Value">Number, text, bool or date; ignored when <paramref name="Formula"/> is set.</param>
/// <param name="Formula">A1 formula without or with the leading "=", for example "SUM(N5:N9)".</param>
/// <param name="Style">Look.</param>
public sealed record StyledCell(object? Value, string? Formula, CellStyle Style);

/// <summary>
/// A free-form sheet: cells placed by row and column with their own style, merges, row heights
/// and frozen rows. For reports whose layout is more than a header and rows (bar bending
/// schedules, title blocks); plain tables use <see cref="SheetTable"/> and <see cref="WorkbookWriter"/>.
/// </summary>
/// <remarks>Rows and columns are 1-based, as in Excel. Only <see cref="StyledWorkbookWriter"/> knows ClosedXML.</remarks>
public sealed class StyledSheet
{
    private readonly Dictionary<(int Row, int Column), StyledCell> _cells = [];
    private readonly List<(int Row1, int Column1, int Row2, int Column2)> _merges = [];
    private readonly Dictionary<int, double> _rowHeights = [];
    private readonly Dictionary<int, double> _columnWidths = [];

    /// <summary>Creates an empty sheet named <paramref name="name"/> (cleaned on write).</summary>
    public StyledSheet(string name) => Name = name ?? throw new ArgumentNullException(nameof(name));

    /// <summary>Sheet name.</summary>
    public string Name { get; }

    /// <summary>Rows frozen at the top (0 = none).</summary>
    public int FreezeRows { get; set; }

    /// <summary>Height in points for every row that has no explicit height; null keeps Excel's default.</summary>
    public double? DefaultRowHeight { get; set; }

    /// <summary>
    /// When set, columns without an explicit width are sized to their longest text plus 2
    /// characters, clamped to (Min, Max). Merged cells and formulas are not measured.
    /// </summary>
    public (double Min, double Max)? AutoFitWidths { get; set; }

    /// <summary>Highest row used.</summary>
    public int LastRow => _cells.Count == 0 ? 0 : _cells.Keys.Max(k => k.Row);

    /// <summary>Places a value.</summary>
    public void Set(int row, int column, object? value, CellStyle? style = null) =>
        _cells[(Check(row), Check(column))] = new StyledCell(value, null, style ?? CellStyle.Default);

    /// <summary>Places a formula.</summary>
    public void SetFormula(int row, int column, string formula, CellStyle? style = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(formula);
        _cells[(Check(row), Check(column))] = new StyledCell(null, formula, style ?? CellStyle.Default);
    }

    /// <summary>Merges a rectangle; the top-left cell's value and style show.</summary>
    public void Merge(int row1, int column1, int row2, int column2)
    {
        if (row2 < row1 || column2 < column1)
        {
            throw new ArgumentException("The merge's end is before its start.", nameof(row2));
        }

        _merges.Add((Check(row1), Check(column1), row2, column2));
    }

    /// <summary>Sets one row's height in points.</summary>
    public void SetRowHeight(int row, double height) => _rowHeights[Check(row)] = height;

    /// <summary>Sets one column's width in characters.</summary>
    public void SetColumnWidth(int column, double width) => _columnWidths[Check(column)] = width;

    /// <summary>The cell at (row, column), or null.</summary>
    public StyledCell? Get(int row, int column) => _cells.TryGetValue((row, column), out var cell) ? cell : null;

    internal IReadOnlyDictionary<(int Row, int Column), StyledCell> Cells => _cells;

    internal IReadOnlyList<(int Row1, int Column1, int Row2, int Column2)> Merges => _merges;

    internal IReadOnlyDictionary<int, double> RowHeights => _rowHeights;

    internal IReadOnlyDictionary<int, double> ColumnWidths => _columnWidths;

    /// <summary>Column widths from content, as <see cref="AutoFitWidths"/> describes.</summary>
    internal Dictionary<int, double> MeasuredWidths()
    {
        var result = new Dictionary<int, double>();
        if (AutoFitWidths is not { } limits)
        {
            return result;
        }

        var merged = new HashSet<(int, int)>();
        foreach (var (r1, c1, r2, c2) in _merges)
        {
            for (var r = r1; r <= r2; r++)
            {
                for (var c = c1; c <= c2; c++)
                {
                    merged.Add((r, c));
                }
            }
        }

        foreach (var ((row, column), cell) in _cells)
        {
            if (cell.Formula is not null || cell.Value is null || merged.Contains((row, column)) || _columnWidths.ContainsKey(column))
            {
                continue;
            }

            var length = Convert.ToString(cell.Value, CultureInfo.InvariantCulture)?.Length ?? 0;
            result[column] = Math.Max(result.GetValueOrDefault(column, limits.Min), length + 2);
        }

        foreach (var column in result.Keys.ToList())
        {
            result[column] = Math.Clamp(result[column], limits.Min, limits.Max);
        }

        return result;
    }

    private static int Check(int index) =>
        index >= 1 ? index : throw new ArgumentOutOfRangeException(nameof(index), index, "Rows and columns start at 1.");
}
