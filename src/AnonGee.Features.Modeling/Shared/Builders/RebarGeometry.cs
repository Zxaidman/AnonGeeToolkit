using AnonGee.Core.RcAutomation;
using AnonGee.Core.Structural;
using AnonGee.Core.Units;
using Autodesk.Revit.DB;

namespace AnonGee.Features.Modeling.Shared.Builders;

/// <summary>
/// Millimetres local to a host, into Revit curves in world feet. Converts; decides nothing.
/// </summary>
/// <remarks>
/// Ported from <c>structural/rebar_geometry.py</c>. <see cref="RebarSpec"/> (Core) works out
/// what a bar is in plain millimetres relative to its host; this turns that into the
/// <see cref="XYZ"/> and <see cref="Curve"/> objects the API wants, offset to where the host
/// stands and turned to the angle it was placed at.
/// </remarks>
public static class RebarGeometry
{
    /// <summary>
    /// Two points closer than this (feet, about 0.8 mm) are the same point. Revit refuses a
    /// line shorter than about 1/32" and a zero-length segment fails the whole sketch.
    /// </summary>
    public const double MinSegmentFeet = 0.0026;

    /// <summary>
    /// One local millimetre point as a world point in feet. Rotation is applied about the
    /// host's own origin before the offset, so a rotated footing's bars turn with the pad.
    /// </summary>
    public static XYZ ToXyz(Point3 pointMm, XYZ? originFeet = null, double rotationDegrees = 0.0)
    {
        var (x, y) = Rotate(pointMm.X, pointMm.Y, rotationDegrees);
        var point = new XYZ(Length.MmToFeet(x), Length.MmToFeet(y), Length.MmToFeet(pointMm.Z));
        return originFeet is null ? point : point.Add(originFeet);
    }

    /// <summary>A host origin in feet from millimetre coordinates.</summary>
    public static XYZ OriginXyz(double xMm = 0.0, double yMm = 0.0, double zMm = 0.0) =>
        new(Length.MmToFeet(xMm), Length.MmToFeet(yMm), Length.MmToFeet(zMm));

    /// <summary>Turns a direction in plan, so a set arrays along the rotated host.</summary>
    public static XYZ RotateVector(Point3 vector, double rotationDegrees = 0.0)
    {
        var (x, y) = Rotate(vector.X, vector.Y, rotationDegrees);
        return new XYZ(x, y, vector.Z);
    }

    /// <summary>
    /// A bar's centreline as Revit lines. Segments shorter than <see cref="MinSegmentFeet"/>
    /// are dropped (and counted) rather than passed on, so a repeated outline point costs the
    /// duplicate instead of the whole bar.
    /// </summary>
    public static (IList<Curve> Curves, int Skipped) LineCurves(BarSpec bar, XYZ? originFeet = null, double rotationDegrees = 0.0)
    {
        ArgumentNullException.ThrowIfNull(bar);
        var points = bar.Points.Select(p => ToXyz(p, originFeet, rotationDegrees)).ToList();
        var curves = new List<Curve>();
        var skipped = 0;
        for (var i = 0; i < points.Count - 1; i++)
        {
            if (points[i].DistanceTo(points[i + 1]) < MinSegmentFeet)
            {
                skipped++;
                continue;
            }

            curves.Add(Line.CreateBound(points[i], points[i + 1]));
        }

        return (curves, skipped);
    }

    /// <summary>
    /// The plane normal Revit wants, which is also the way a shape-driven set arrays: a footing
    /// layer running along X and spaced along Y has to hand over Y. Defaults to +Z.
    /// </summary>
    public static XYZ NormalFor(Point3? arrayVector, double rotationDegrees = 0.0) =>
        RotateVector(arrayVector ?? new Point3(0.0, 0.0, 1.0), rotationDegrees);

    /// <summary>Total length of a curve list in feet, for reporting what was built.</summary>
    public static double LengthFeet(IEnumerable<Curve> curves) => curves?.Sum(c => c.Length) ?? 0.0;

    private static (double X, double Y) Rotate(double x, double y, double degrees)
    {
        if (degrees == 0.0)
        {
            return (x, y);
        }

        var angle = Angle.DegreesToRadians(degrees);
        var (sin, cos) = Math.SinCos(angle);
        return ((x * cos) - (y * sin), (x * sin) + (y * cos));
    }
}
