using AnonGee.Core.Geometry2D;

namespace AnonGee.Core.Sheets;

/// <summary>Where newly placed viewports go on a sheet.</summary>
/// <param name="Centres">Centre of each box, in the order given.</param>
/// <param name="Fits">False when the boxes overflow the area; they are still laid out, starting at its top.</param>
public sealed record ViewportArrangement(IReadOnlyList<Point2> Centres, bool Fits);

/// <summary>
/// Lays viewport boxes out in rows inside a sheet's drawing area, the way a person would:
/// left to right in list order, a new row when the next box does not fit, every row centred,
/// and the whole block centred vertically. Units are whatever the caller uses (Revit feet).
/// </summary>
/// <remarks>
/// Shelf packing in list order rather than an optimal packing: the workbook's view order is the
/// reading order people expect on the sheet, and the result is easy to predict and adjust.
/// </remarks>
public static class ViewportLayout
{
    /// <summary>Arranges boxes of the given sizes in <paramref name="area"/> with <paramref name="gap"/> between them.</summary>
    public static ViewportArrangement Arrange(Rect2 area, IReadOnlyList<(double Width, double Height)> boxes, double gap)
    {
        ArgumentNullException.ThrowIfNull(boxes);
        ArgumentOutOfRangeException.ThrowIfNegative(gap);
        if (boxes.Count == 0)
        {
            return new ViewportArrangement([], true);
        }

        // 1. Break into rows.
        var rows = new List<List<int>>();
        var current = new List<int>();
        var width = 0.0;
        for (var i = 0; i < boxes.Count; i++)
        {
            var w = boxes[i].Width;
            if (current.Count > 0 && width + gap + w > area.Width)
            {
                rows.Add(current);
                current = [];
                width = 0;
            }

            width += (current.Count > 0 ? gap : 0) + w;
            current.Add(i);
        }

        rows.Add(current);

        // 2. Measure.
        var rowWidths = rows.Select(r => r.Sum(i => boxes[i].Width) + (gap * (r.Count - 1))).ToList();
        var rowHeights = rows.Select(r => r.Max(i => boxes[i].Height)).ToList();
        var total = rowHeights.Sum() + (gap * (rows.Count - 1));
        var fits = total <= area.Height + 1e-9 && rowWidths.All(w => w <= area.Width + 1e-9);

        // 3. Place: centred block, or from the top when it is taller than the area.
        var top = total <= area.Height ? area.Centre.Y + (total / 2) : area.MaxY;
        var centres = new Point2[boxes.Count];
        for (var r = 0; r < rows.Count; r++)
        {
            var x = area.Centre.X - (rowWidths[r] / 2);
            var y = top - (rowHeights[r] / 2);
            foreach (var i in rows[r])
            {
                centres[i] = new Point2(x + (boxes[i].Width / 2), y);
                x += boxes[i].Width + gap;
            }

            top -= rowHeights[r] + gap;
        }

        return new ViewportArrangement(centres, fits);
    }
}
