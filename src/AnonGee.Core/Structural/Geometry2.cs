namespace AnonGee.Core.Structural;

/// <summary>A point in plan, in millimetres.</summary>
/// <param name="X">Easting.</param>
/// <param name="Y">Northing.</param>
public readonly record struct Point2(double X, double Y);

/// <summary>A point in a host's own frame, in millimetres; Z up from the bottom face.</summary>
/// <param name="X">Along X.</param>
/// <param name="Y">Along Y.</param>
/// <param name="Z">Up.</param>
public readonly record struct Point3(double X, double Y, double Z);

/// <summary>A straight line in plan between two points, in millimetres.</summary>
/// <param name="Start">First end.</param>
/// <param name="End">Second end.</param>
public readonly record struct Segment2(Point2 Start, Point2 End);

/// <summary>
/// The plan geometry the datum and placement rules need: crossing two grids, comparing
/// two grid lines, sliding one onto another. Pure, so every rule is tested off Revit.
/// </summary>
public static class GridGeometry
{
    /// <summary>
    /// Two grids closer to parallel than this do not cross usefully: below it the crossing
    /// runs off to somewhere arithmetically real and architecturally nonsense.
    /// </summary>
    public const double MinCross = 1e-6;

    /// <summary>
    /// Where two segments' infinite lines cross, or why not.
    /// </summary>
    /// <remarks>
    /// Infinite lines rather than the drawn segments, because a grid bubble stops where the
    /// drawing needed it to and a footing can sit on the crossing of two grids whose drawn
    /// lengths never reach each other.
    /// </remarks>
    public static (Point2? Point, string? Note) Cross(Segment2 first, Segment2 second)
    {
        var dx1 = first.End.X - first.Start.X;
        var dy1 = first.End.Y - first.Start.Y;
        var dx2 = second.End.X - second.Start.X;
        var dy2 = second.End.Y - second.Start.Y;
        var denominator = (dx1 * dy2) - (dy1 * dx2);
        if (Math.Abs(denominator) < MinCross)
        {
            return (null, "the two grids are parallel");
        }

        var t = (((second.Start.X - first.Start.X) * dy2) - ((second.Start.Y - first.Start.Y) * dx2)) / denominator;
        return (new Point2(first.Start.X + (t * dx1), first.Start.Y + (t * dy1)), null);
    }

    /// <summary>A unit vector for an angle in degrees: 0 is +X, 90 is +Y.</summary>
    public static Point2 Direction(double angleDegrees)
    {
        var radians = angleDegrees * Math.PI / 180.0;
        return new Point2(Math.Cos(radians), Math.Sin(radians));
    }

    /// <summary>
    /// The angle of a line in degrees, folded into 0 &lt;= angle &lt; 180. A grid drawn
    /// left-to-right and the same grid drawn right-to-left are one grid.
    /// </summary>
    public static double AngleOf(Segment2 line)
    {
        var angle = Math.Atan2(line.End.Y - line.Start.Y, line.End.X - line.Start.X) * 180.0 / Math.PI;
        return PyMod(angle, 180.0);
    }

    /// <summary>How far apart two directions are, modulo half a turn.</summary>
    public static double AngleGap(double first, double second)
    {
        var gap = PyMod(Math.Abs(PyMod(first, 180.0) - PyMod(second, 180.0)), 180.0);
        return Math.Min(gap, 180.0 - gap);
    }

    /// <summary>Perpendicular distance from a point to an infinite line.</summary>
    public static double DistanceToLine(Point2 point, Segment2 line)
    {
        var dx = line.End.X - line.Start.X;
        var dy = line.End.Y - line.Start.Y;
        var length = Math.Sqrt((dx * dx) + (dy * dy));
        if (length < 1e-9)
        {
            return Math.Sqrt(Math.Pow(point.X - line.Start.X, 2) + Math.Pow(point.Y - line.Start.Y, 2));
        }

        return Math.Abs((dy * (point.X - line.Start.X)) - (dx * (point.Y - line.Start.Y))) / length;
    }

    /// <summary>
    /// Are these the same infinite line? Same direction, and one line's start on the other.
    /// </summary>
    /// <remarks>
    /// Not the same segment: grid extents are adjusted by hand in nearly every view, so
    /// comparing endpoints would report all of them as needing a change and undo the work.
    /// </remarks>
    public static bool SameLine(Segment2? first, Segment2? second, double positionToleranceMm = 1.0, double angleToleranceDegrees = 0.05)
    {
        if (first is null || second is null)
        {
            return false;
        }

        if (AngleGap(AngleOf(first.Value), AngleOf(second.Value)) > angleToleranceDegrees)
        {
            return false;
        }

        return DistanceToLine(first.Value.Start, second.Value) <= positionToleranceMm;
    }

    /// <summary>
    /// How far to slide <paramref name="current"/> so it lies on <paramref name="wanted"/>'s
    /// line, perpendicular only.
    /// </summary>
    /// <remarks>
    /// The two are known to be parallel when this is called, so sliding along their shared
    /// direction would move the grid without changing where it is, and drag its extents off
    /// the building for no reason.
    /// </remarks>
    public static Point2 PerpendicularShift(Segment2 current, Segment2 wanted)
    {
        var dx = current.End.X - current.Start.X;
        var dy = current.End.Y - current.Start.Y;
        var length = Math.Sqrt((dx * dx) + (dy * dy));
        if (length < 1e-9)
        {
            return new Point2(wanted.Start.X - current.Start.X, wanted.Start.Y - current.Start.Y);
        }

        var nx = -dy / length;
        var ny = dx / length;
        var distance = (nx * (wanted.Start.X - current.Start.X)) + (ny * (wanted.Start.Y - current.Start.Y));
        return new Point2(nx * distance, ny * distance);
    }

    /// <summary>Rotates a plan point about the origin by <paramref name="degrees"/>.</summary>
    public static Point2 Rotate(Point2 point, double degrees)
    {
        if (degrees == 0)
        {
            return point;
        }

        var radians = degrees * Math.PI / 180.0;
        var cos = Math.Cos(radians);
        var sin = Math.Sin(radians);
        return new Point2((point.X * cos) - (point.Y * sin), (point.X * sin) + (point.Y * cos));
    }

    /// <summary>Python's modulo: the result takes the sign of the divisor.</summary>
    internal static double PyMod(double value, double divisor)
    {
        var result = value % divisor;
        if (result != 0 && (result < 0) != (divisor < 0))
        {
            result += divisor;
        }

        return result;
    }
}
