using System.Globalization;
using AnonGee.Core.Geometry2D;
using AnonGee.Core.Units;

namespace AnonGee.Core.DistanceRounding;

/// <summary>Plan directions folded to half a turn: a direction and its opposite are the same.</summary>
public static class PlanDirection
{
    /// <summary>Direction of (<paramref name="x"/>, <paramref name="y"/>) in degrees, folded to [0, 180).</summary>
    public static double AngleOf(double x, double y)
    {
        var a = Angle.RadiansToDegrees(Math.Atan2(y, x)) % 180.0;
        if (a < 0)
        {
            a += 180.0;
        }

        // 179.9999999 and 180 are the same direction as 0; keep the fold closed.
        return a >= 180.0 ? a - 180.0 : a;
    }

    /// <summary>Smallest difference between two folded directions, 0..90 degrees.</summary>
    public static double Delta(double a, double b)
    {
        var d = Math.Abs(a - b) % 180.0;
        return Math.Min(d, 180.0 - d);
    }

    /// <summary>Unit vector of a direction in degrees.</summary>
    public static Point2 Axis(double degrees)
    {
        var radians = Angle.DegreesToRadians(degrees);
        return new Point2(Math.Cos(radians), Math.Sin(radians));
    }

    /// <summary>"90.00 deg", the label a group is shown with.</summary>
    public static string Label(double degrees) => degrees.ToString("0.00", CultureInfo.InvariantCulture) + " deg";
}

/// <summary>
/// An element as Round Element Distance sees it for grouping: its id and the in-plan normals it
/// can be measured along (a wall has one, a rectangular column two).
/// </summary>
/// <param name="Id">Element id.</param>
/// <param name="Normals">Candidate measuring directions (any length; only the direction counts).</param>
public sealed record DirectedElement(long Id, IReadOnlyList<Point2> Normals);

/// <summary>A family of parallel elements, measured along one shared axis from one datum.</summary>
/// <param name="Angle">Representative direction, degrees in [0, 180).</param>
/// <param name="MemberIds">Elements with a normal within tolerance of <paramref name="Angle"/>.</param>
public sealed record DirectionGroup(double Angle, IReadOnlyList<long> MemberIds)
{
    /// <summary>Unit measuring axis.</summary>
    public Point2 Axis => PlanDirection.Axis(Angle);

    /// <summary>"90.00 deg".</summary>
    public string Label => PlanDirection.Label(Angle);
}

/// <summary>Sorts a selection into direction groups.</summary>
/// <remarks>
/// Ported from RoundElementDist 1.1.0 <c>build_direction_groups</c>: every parallel family gets
/// its own datum and its own measuring axis, so angled walls and columns are measured along
/// their own normal. An element with two normals (a column) can be in two groups.
/// </remarks>
public static class DirectionGrouper
{
    /// <summary>Groups <paramref name="elements"/>; the largest group comes first.</summary>
    public static IReadOnlyList<DirectionGroup> Build(IReadOnlyList<DirectedElement> elements, double toleranceDegrees)
    {
        ArgumentNullException.ThrowIfNull(elements);
        var representatives = new List<double>();
        foreach (var element in elements)
        {
            foreach (var normal in element.Normals)
            {
                var angle = PlanDirection.AngleOf(normal.X, normal.Y);
                if (!representatives.Any(r => PlanDirection.Delta(angle, r) <= toleranceDegrees))
                {
                    representatives.Add(angle);
                }
            }
        }

        var groups = new List<DirectionGroup>();
        foreach (var representative in representatives)
        {
            var members = elements
                .Where(e => IsAligned(e.Normals, representative, toleranceDegrees))
                .Select(e => e.Id)
                .ToList();
            if (members.Count > 0)
            {
                groups.Add(new DirectionGroup(representative, members));
            }
        }

        // OrderByDescending is stable: equal sizes keep discovery order, as Python's sort did.
        return groups.OrderByDescending(g => g.MemberIds.Count).ToList();
    }

    /// <summary>True when any of <paramref name="normals"/> is within tolerance of <paramref name="angle"/>.</summary>
    public static bool IsAligned(IEnumerable<Point2> normals, double angle, double toleranceDegrees) =>
        normals.Any(n => PlanDirection.Delta(PlanDirection.AngleOf(n.X, n.Y), angle) <= toleranceDegrees);
}
