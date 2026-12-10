using AnonGee.Core.Geometry2D;
using AnonGee.Core.Geometry3D;
using Autodesk.Revit.DB;

namespace AnonGee.Revit.Geometry;

/// <summary>
/// Converts between Revit's geometry types and the Revit-free Core types, so the maths lives in
/// Core (and is tested there) and this layer only reads and writes.
/// </summary>
public static class GeometryConversions
{
    /// <summary>Revit point to Core point.</summary>
    public static Point3 ToPoint3(this XYZ point)
    {
        ArgumentNullException.ThrowIfNull(point);
        return new Point3(point.X, point.Y, point.Z);
    }

    /// <summary>Revit point to its plan position.</summary>
    public static Point2 ToPoint2(this XYZ point)
    {
        ArgumentNullException.ThrowIfNull(point);
        return new Point2(point.X, point.Y);
    }

    /// <summary>Core point to Revit point.</summary>
    public static XYZ ToXyz(this Point3 point) => new(point.X, point.Y, point.Z);

    /// <summary>
    /// A 3D view section box for <paramref name="box"/>: the transform turns it about Z and moves
    /// it to the box centre, and Min / Max are the half-extents about that centre.
    /// </summary>
    public static BoundingBoxXYZ ToSectionBox(this OrientedBox box)
    {
        var transform = Transform.Identity;
        transform.Origin = box.Center.ToXyz();
        transform.BasisX = box.AxisU.ToXyz();
        transform.BasisY = box.AxisV.ToXyz();
        transform.BasisZ = XYZ.BasisZ;
        return new BoundingBoxXYZ
        {
            Transform = transform,
            Min = new XYZ(-box.Width / 2, -box.Depth / 2, -box.Height / 2),
            Max = new XYZ(box.Width / 2, box.Depth / 2, box.Height / 2),
        };
    }

    /// <summary>The box <c>ViewSection.CreateSection</c> takes for <paramref name="frame"/>.</summary>
    public static BoundingBoxXYZ ToBoundingBox(this SectionFrame frame)
    {
        var transform = Transform.Identity;
        transform.Origin = frame.Origin.ToXyz();
        transform.BasisX = frame.BasisX.ToXyz();
        transform.BasisY = frame.BasisY.ToXyz();
        transform.BasisZ = frame.BasisZ.ToXyz();
        return new BoundingBoxXYZ { Transform = transform, Min = frame.Min.ToXyz(), Max = frame.Max.ToXyz() };
    }

    /// <summary>The eight corners of <paramref name="box"/> in model coordinates (its transform applied).</summary>
    public static IReadOnlyList<XYZ> Corners(this BoundingBoxXYZ box)
    {
        ArgumentNullException.ThrowIfNull(box);
        var t = box.Transform ?? Transform.Identity;
        var corners = new List<XYZ>(8);
        foreach (var z in new[] { box.Min.Z, box.Max.Z })
        {
            foreach (var y in new[] { box.Min.Y, box.Max.Y })
            {
                foreach (var x in new[] { box.Min.X, box.Max.X })
                {
                    corners.Add(t.OfPoint(new XYZ(x, y, z)));
                }
            }
        }

        return corners;
    }
}
