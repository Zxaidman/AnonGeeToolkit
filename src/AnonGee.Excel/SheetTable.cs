namespace AnonGee.Excel;

/// <summary>A sheet as plain data: a header row and value rows.</summary>
/// <param name="Name">Sheet name. Excel allows 31 characters and no <c>[]:*?/\</c>; <see cref="WorkbookWriter"/> cleans it.</param>
/// <param name="Headers">Column titles.</param>
/// <param name="Rows">Values, one array per row. Numbers stay numbers in Excel; null leaves the cell empty.</param>
public sealed record SheetTable(string Name, IReadOnlyList<string> Headers, IReadOnlyList<IReadOnlyList<object?>> Rows)
{
    /// <summary>Optional title written above the table (row 1), for example the schedule name.</summary>
    public string? Title { get; init; }

    /// <summary>Freeze the header row so it stays visible while scrolling. Default on.</summary>
    public bool FreezeHeader { get; init; } = true;

    /// <summary>Turn on Excel's filter buttons on the header row. Default on.</summary>
    public bool AutoFilter { get; init; } = true;

    /// <summary>
    /// 0-based columns people should not edit (keys, reference values). They are shaded grey so
    /// it shows; the sheet is not protected, so sorting and filtering keep working.
    /// </summary>
    public IReadOnlyCollection<int> ReadOnlyColumns { get; init; } = [];

    /// <summary>Hide the sheet (bookkeeping a tool reads back). Default off.</summary>
    public bool Hidden { get; init; }
}
