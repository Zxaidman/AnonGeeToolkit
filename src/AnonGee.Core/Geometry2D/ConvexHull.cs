namespace AnonGee.Core.Geometry2D;

/// <summary>Convex hull of a plan point set (Andrew's monotone chain, O(n log n)).</summary>
/// <remarks>
/// Chosen over Graham scan because it needs no angle sorting (only lexicographic order), so it
/// is exact for collinear and duplicate points, which element geometry produces plenty of.
/// </remarks>
public static class ConvexHull
{
    /// <summary>
    /// The hull vertices counter-clockwise, starting at the lowest-left point, with collinear
    /// points dropped. Fewer than three distinct points come back as they are (deduplicated).
    /// </summary>
    /// <param name="points">Any number of points, in any order.</param>
    /// <param name="tolerance">Points closer than this are the same point.</param>
    public static IReadOnlyList<Point2> Of(IEnumerable<Point2> points, double tolerance = 1e-9)
    {
        ArgumentNullException.ThrowIfNull(points);
        var sorted = points
            .Where(p => double.IsFinite(p.X) && double.IsFinite(p.Y))
            .OrderBy(p => p.X)
            .ThenBy(p => p.Y)
            .ToList();
        var distinct = new List<Point2>(sorted.Count);
        foreach (var p in sorted)
        {
            if (distinct.Count == 0 || distinct[^1].DistanceTo(p) > tolerance)
            {
                distinct.Add(p);
            }
        }

        if (distinct.Count < 3)
        {
            return distinct;
        }

        // Lower hull then upper hull; a non-left turn (cross <= 0) pops, which also drops collinear points.
        var hull = new Point2[distinct.Count * 2];
        var k = 0;
        foreach (var p in distinct)
        {
            while (k >= 2 && Turn(hull[k - 2], hull[k - 1], p) <= tolerance)
            {
                k--;
            }

            hull[k++] = p;
        }

        for (int i = distinct.Count - 2, lower = k + 1; i >= 0; i--)
        {
            var p = distinct[i];
            while (k >= lower && Turn(hull[k - 2], hull[k - 1], p) <= tolerance)
            {
                k--;
            }

            hull[k++] = p;
        }

        // The last point repeats the first.
        return hull.Take(k - 1).ToList();
    }

    private static double Turn(Point2 a, Point2 b, Point2 c) => (b - a).Cross(c - a);
}
