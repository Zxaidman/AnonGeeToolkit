namespace AnonGee.Core.Geometry2D;

/// <summary>
/// A rectangle in plan, turned by <see cref="Angle"/> about the origin: its sides run along
/// <see cref="AxisU"/> and <see cref="AxisV"/>, and its extents are measured along those axes.
/// </summary>
/// <param name="Angle">Rotation of the U axis from the model X axis, in radians, in [0, π/2).</param>
/// <param name="MinU">Smallest coordinate along <see cref="AxisU"/>.</param>
/// <param name="MaxU">Largest coordinate along <see cref="AxisU"/>.</param>
/// <param name="MinV">Smallest coordinate along <see cref="AxisV"/>.</param>
/// <param name="MaxV">Largest coordinate along <see cref="AxisV"/>.</param>
public readonly record struct RotatedRectangle(double Angle, double MinU, double MaxU, double MinV, double MaxV)
{
    /// <summary>Unit vector of the rectangle's first side.</summary>
    public Point2 AxisU => new(Math.Cos(Angle), Math.Sin(Angle));

    /// <summary>Unit vector of the second side (U turned 90° counter-clockwise).</summary>
    public Point2 AxisV => new(-Math.Sin(Angle), Math.Cos(Angle));

    /// <summary>Length along U.</summary>
    public double Width => MaxU - MinU;

    /// <summary>Length along V.</summary>
    public double Depth => MaxV - MinV;

    /// <summary>Plan area.</summary>
    public double Area => Width * Depth;
}

/// <summary>The smallest-area rectangle (any rotation) that holds a set of plan points.</summary>
/// <remarks>
/// The minimum rectangle has one side on a convex-hull edge (Freeman and Shapira, 1975), so
/// trying each hull edge direction is exact. This is O(h²) in the hull size h rather than the
/// O(h) of rotating calipers: hulls of element geometry have tens to a few hundred vertices,
/// where the simpler loop is fast enough and much easier to verify.
/// </remarks>
public static class MinimumAreaRectangle
{
    /// <summary>
    /// When the axis-aligned rectangle is at most this much larger (relative) than the tightest one,
    /// keep it: a 0.01° turn from tessellation noise helps nobody and makes views look skewed.
    /// </summary>
    public const double AxisPreference = 1e-3;

    /// <summary>The rectangle on the model axes (angle 0) holding <paramref name="points"/>.</summary>
    /// <exception cref="ArgumentException">No points.</exception>
    public static RotatedRectangle AxisAligned(IEnumerable<Point2> points) => Along(Materialise(points), 0);

    /// <summary>The tightest rectangle holding <paramref name="points"/>, preferring the model axes on a near tie.</summary>
    /// <exception cref="ArgumentException">No points.</exception>
    public static RotatedRectangle Of(IEnumerable<Point2> points)
    {
        var list = Materialise(points);
        var axis = Along(list, 0);
        var hull = ConvexHull.Of(list);
        if (hull.Count < 3)
        {
            // A point or a segment: align with the segment so it has zero depth, not a diagonal box.
            return hull.Count == 2 ? Along(list, NormaliseAngle(Direction(hull[0], hull[1]))) : axis;
        }

        var best = axis;
        for (var i = 0; i < hull.Count; i++)
        {
            var candidate = Along(hull, NormaliseAngle(Direction(hull[i], hull[(i + 1) % hull.Count])));
            if (candidate.Area < best.Area)
            {
                best = candidate;
            }
        }

        // Re-project every point on the winning angle (the hull holds them all, but keep it exact).
        best = Along(list, best.Angle);
        return axis.Area <= best.Area * (1 + AxisPreference) ? axis : best;
    }

    /// <summary>The rectangle at <paramref name="angle"/> (radians) holding <paramref name="points"/>.</summary>
    public static RotatedRectangle Along(IReadOnlyList<Point2> points, double angle)
    {
        ArgumentNullException.ThrowIfNull(points);
        if (points.Count == 0)
        {
            throw new ArgumentException("At least one point is needed.", nameof(points));
        }

        var u = new Point2(Math.Cos(angle), Math.Sin(angle));
        var v = new Point2(-u.Y, u.X);
        double minU = double.MaxValue, maxU = double.MinValue, minV = double.MaxValue, maxV = double.MinValue;
        foreach (var p in points)
        {
            var pu = p.Dot(u);
            var pv = p.Dot(v);
            minU = Math.Min(minU, pu);
            maxU = Math.Max(maxU, pu);
            minV = Math.Min(minV, pv);
            maxV = Math.Max(maxV, pv);
        }

        return new RotatedRectangle(angle, minU, maxU, minV, maxV);
    }

    /// <summary>Folds any angle into [0, π/2): a rectangle turned by 90° is the same rectangle.</summary>
    public static double NormaliseAngle(double angle)
    {
        var quarter = Math.PI / 2;
        var folded = angle % quarter;
        if (folded < 0)
        {
            folded += quarter;
        }

        // Treat a hair under 90° as 0° so the axis-aligned case compares equal.
        return quarter - folded < 1e-12 ? 0 : folded;
    }

    private static double Direction(Point2 a, Point2 b) => Math.Atan2(b.Y - a.Y, b.X - a.X);

    private static List<Point2> Materialise(IEnumerable<Point2> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        var list = points.Where(p => double.IsFinite(p.X) && double.IsFinite(p.Y)).ToList();
        if (list.Count == 0)
        {
            throw new ArgumentException("At least one point is needed.", nameof(points));
        }

        return list;
    }
}
