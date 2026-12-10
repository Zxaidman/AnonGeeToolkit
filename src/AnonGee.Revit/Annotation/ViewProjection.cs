using AnonGee.Core.Annotation;
using AnonGee.Core.Geometry2D;
using Autodesk.Revit.DB;

namespace AnonGee.Revit.Annotation;

/// <summary>
/// Maps model points into a view's own 2D plane (U along the view's right direction, V along
/// its up direction, both from the view origin) and back.
/// </summary>
/// <remarks>
/// Temporary home: the Section and Callout Box work adds the general version
/// (<c>AnonGee.Revit.Geometry.ViewGeometry.PlaneOf</c>); this class becomes a thin wrapper
/// over it, or goes, once that lands.
/// </remarks>
public sealed class ViewProjection
{
    private readonly XYZ _origin;
    private readonly XYZ _right;
    private readonly XYZ _up;
    private readonly XYZ _normal;

    /// <summary>Creates the projection for <paramref name="view"/>.</summary>
    public ViewProjection(View view)
    {
        ArgumentNullException.ThrowIfNull(view);
        _origin = view.Origin;
        _right = view.RightDirection.Normalize();
        _up = view.UpDirection.Normalize();
        _normal = view.ViewDirection.Normalize();
    }

    /// <summary>The point in view coordinates (feet).</summary>
    public Point2 ToView(XYZ point)
    {
        ArgumentNullException.ThrowIfNull(point);
        var d = point.Subtract(_origin);
        return new Point2(d.DotProduct(_right), d.DotProduct(_up));
    }

    /// <summary>A shift in view coordinates as a model vector.</summary>
    public XYZ ToModelVector(Point2 delta) => _right.Multiply(delta.X).Add(_up.Multiply(delta.Y));

    /// <summary>
    /// The model point for view point <paramref name="point"/>, at the same depth (distance along
    /// the view direction) as <paramref name="depthOf"/>.
    /// </summary>
    public XYZ ToModel(Point2 point, XYZ depthOf)
    {
        ArgumentNullException.ThrowIfNull(depthOf);
        var depth = depthOf.Subtract(_origin).DotProduct(_normal);
        return _origin.Add(ToModelVector(point)).Add(_normal.Multiply(depth));
    }

    /// <summary>The rectangle a model bounding box covers in this view (all 8 corners projected).</summary>
    public ViewRect Rect(BoundingBoxXYZ box)
    {
        ArgumentNullException.ThrowIfNull(box);
        var t = box.Transform ?? Transform.Identity;
        var corners = new List<Point2>(8);
        foreach (var x in new[] { box.Min.X, box.Max.X })
        {
            foreach (var y in new[] { box.Min.Y, box.Max.Y })
            {
                foreach (var z in new[] { box.Min.Z, box.Max.Z })
                {
                    corners.Add(ToView(t.OfPoint(new XYZ(x, y, z))));
                }
            }
        }

        return ViewRect.Around(corners);
    }
}
