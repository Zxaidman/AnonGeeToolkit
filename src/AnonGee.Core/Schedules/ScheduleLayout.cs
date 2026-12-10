namespace AnonGee.Core.Schedules;

/// <summary>Reads the shape of an exported schedule: where the title ends and the body starts.</summary>
public static class ScheduleLayout
{
    /// <summary>Narrowest column, in Excel character units.</summary>
    public const double MinColumnWidth = 5;

    /// <summary>Widest estimated column, in Excel character units.</summary>
    public const double MaxColumnWidth = 45;

    /// <summary>
    /// The 1-based row holding the column headers. Revit writes either
    /// title / blank / headers (3) or title / headers (2).
    /// </summary>
    public static int HeaderRow(IReadOnlyList<IReadOnlyList<string>> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Count >= 3
            && rows[1].All(v => string.IsNullOrWhiteSpace(v))
            && rows[2].Any(v => !string.IsNullOrWhiteSpace(v)))
        {
            return 3;
        }

        return 2;
    }

    /// <summary>
    /// A tight column width estimate from the longest value in rows 2 to 199 (the merged title
    /// row is left out so a long schedule name cannot widen column A).
    /// </summary>
    /// <param name="rows">The sheet's cell values, row by row.</param>
    /// <param name="column">0-based column.</param>
    public static double EstimateColumnWidth(IReadOnlyList<IReadOnlyList<object?>> rows, int column)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var longest = 0;
        for (var r = 1; r < Math.Min(rows.Count, 199); r++)
        {
            var row = rows[r];
            if (column < row.Count && row[column] is { } value)
            {
                longest = Math.Max(longest, Convert.ToString(value, System.Globalization.CultureInfo.CurrentCulture)?.Length ?? 0);
            }
        }

        // The body font is smaller than Excel's default, so a character needs a little less than
        // one width unit. No extra padding.
        var width = (longest * 0.92) + 0.7;
        return Math.Clamp(width, MinColumnWidth, MaxColumnWidth);
    }
}
