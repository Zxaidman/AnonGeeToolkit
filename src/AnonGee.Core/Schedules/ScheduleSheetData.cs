namespace AnonGee.Core.Schedules;

/// <summary>An exported schedule ready for a worksheet.</summary>
/// <param name="Cells">Every row, padded to the same width; body values unit-stripped when asked.</param>
/// <param name="HeaderRow">1-based row holding the column headers.</param>
/// <param name="ColumnWidths">Estimated width of each column, in Excel character units.</param>
public sealed record ScheduleSheetData(IReadOnlyList<IReadOnlyList<object?>> Cells, int HeaderRow, IReadOnlyList<double> ColumnWidths)
{
    /// <summary>
    /// Shapes the rows Revit exported: finds the header row, pads short rows, strips units from
    /// the body (before alignment is decided, so numbers end up right-aligned), and estimates
    /// column widths.
    /// </summary>
    /// <param name="rows">Rows parsed from the export, title first.</param>
    /// <param name="stripUnits">Turn "1,250 mm" into 1250 in body cells.</param>
    public static ScheduleSheetData Prepare(IReadOnlyList<IReadOnlyList<string>> rows, bool stripUnits)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Count == 0)
        {
            return new ScheduleSheetData([], 1, []);
        }

        var header = ScheduleLayout.HeaderRow(rows);
        var columns = rows.Max(r => r.Count);
        var cells = new List<IReadOnlyList<object?>>(rows.Count);
        for (var r = 0; r < rows.Count; r++)
        {
            var isBody = r + 1 > header;
            var row = new object?[columns];
            for (var c = 0; c < columns; c++)
            {
                var text = c < rows[r].Count ? rows[r][c] : string.Empty;
                row[c] = isBody && stripUnits ? UnitStripper.Strip(text) : text;
            }

            cells.Add(row);
        }

        var widths = Enumerable.Range(0, columns).Select(c => ScheduleLayout.EstimateColumnWidth(cells, c)).ToList();
        return new ScheduleSheetData(cells, header, widths);
    }
}
