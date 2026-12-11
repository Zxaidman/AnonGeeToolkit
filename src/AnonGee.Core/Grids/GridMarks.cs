namespace AnonGee.Core.Grids;

/// <summary>A straight grid line in plan: its name and two points on it (feet).</summary>
/// <param name="Name">Grid name: "A", "3".</param>
/// <param name="X1">First point X.</param>
/// <param name="Y1">First point Y.</param>
/// <param name="X2">Second point X.</param>
/// <param name="Y2">Second point Y.</param>
public sealed record GridLine2D(string Name, double X1, double Y1, double X2, double Y2)
{
    /// <summary>Distance from (x, y) to the grid's infinite line; null when the two points coincide.</summary>
    public double? DistanceTo(double x, double y)
    {
        var dx = X2 - X1;
        var dy = Y2 - Y1;
        var length = Math.Sqrt((dx * dx) + (dy * dy));
        return length < 1e-9 ? null : Math.Abs((dx * (Y1 - y)) - (dy * (X1 - x))) / length;
    }

    /// <summary>True when this grid runs the same way as <paramref name="other"/> (within about 1°).</summary>
    public bool IsParallelTo(GridLine2D other)
    {
        ArgumentNullException.ThrowIfNull(other);
        var (ax, ay) = (X2 - X1, Y2 - Y1);
        var (bx, by) = (other.X2 - other.X1, other.Y2 - other.Y1);
        var cross = Math.Abs((ax * by) - (ay * bx));
        var lengths = Math.Sqrt((ax * ax) + (ay * ay)) * Math.Sqrt((bx * bx) + (by * by));
        return lengths < 1e-12 || cross / lengths < 0.0175; // sin(1°)
    }
}

/// <summary>
/// The grid mark of a point, such as "A-3": the nearest grid in each of two directions, within a
/// tolerance. Lets a list of columns be searched by grid.
/// </summary>
public static class GridMarks
{
    /// <summary>
    /// The mark at (<paramref name="x"/>, <paramref name="y"/>): "A-3" at a crossing, "A" beside one
    /// grid, empty when no grid is within <paramref name="tolerance"/>. Letter names come first.
    /// </summary>
    /// <param name="x">Point X, feet.</param>
    /// <param name="y">Point Y, feet.</param>
    /// <param name="grids">Straight grids of the model.</param>
    /// <param name="tolerance">Largest distance from a grid that still counts as on it, feet.</param>
    public static string At(double x, double y, IReadOnlyList<GridLine2D> grids, double tolerance)
    {
        ArgumentNullException.ThrowIfNull(grids);
        var near = grids
            .Select(g => (Grid: g, Distance: g.DistanceTo(x, y)))
            .Where(g => g.Distance is { } d && d <= tolerance)
            .OrderBy(g => g.Distance)
            .Select(g => g.Grid)
            .ToList();
        if (near.Count == 0)
        {
            return string.Empty;
        }

        var first = near[0];
        var second = near.Skip(1).FirstOrDefault(g => !g.IsParallelTo(first));
        if (second is null)
        {
            return first.Name;
        }

        // "A-3" rather than "3-A": the lettered grid first, as drawings write it.
        return StartsWithLetter(second.Name) && !StartsWithLetter(first.Name)
            ? $"{second.Name}-{first.Name}"
            : $"{first.Name}-{second.Name}";
    }

    private static bool StartsWithLetter(string name) => name.Length > 0 && char.IsLetter(name[0]);
}
