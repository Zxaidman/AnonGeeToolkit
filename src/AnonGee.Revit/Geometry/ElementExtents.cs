using AnonGee.Core.Geometry2D;
using AnonGee.Core.Geometry3D;
using Autodesk.Revit.DB;

namespace AnonGee.Revit.Geometry;

/// <summary>
/// Reads how much space an element takes, as Revit-free <see cref="BoxSource"/>s and points:
/// rooms and spaces by their boundary and height, everything else by its geometry.
/// </summary>
/// <remarks>
/// Bounding boxes are axis-aligned, so a diagonal wall's box is far larger than the wall. Reading
/// the actual geometry vertices lets <see cref="BoxFitter"/> turn a box to fit it; the bounding box
/// is only the fallback for elements without readable geometry.
/// </remarks>
public static class ElementExtents
{
    private static readonly Options GeometryOptions = new()
    {
        DetailLevel = ViewDetailLevel.Medium,
        ComputeReferences = false,
        IncludeNonVisibleObjects = false,
    };

    /// <summary>
    /// The element's outline in plan and its height range. Rooms and spaces use their finish
    /// boundary and their bounding box height (up to the upper limit); Revit links and CAD imports
    /// their bounding box; other elements their geometry. Empty <see cref="BoxSource.PlanPoints"/> when nothing could be read.
    /// </summary>
    /// <param name="element">A model element.</param>
    /// <param name="label">The label the user sees for it.</param>
    public static BoxSource Read(Element element, string label)
    {
        ArgumentNullException.ThrowIfNull(element);
        var points = element switch
        {
            SpatialElement spatial => BoundaryPoints(spatial),

            // A link or a CAD import holds a whole model: its bounding box is enough and far faster.
            RevitLinkInstance or ImportInstance => [],
            _ => GeometryPoints(element),
        };
        var box = element.get_BoundingBox(null);
        if (points.Count == 0 && box is not null)
        {
            points = box.Corners().ToList();
        }

        if (points.Count == 0)
        {
            return new BoxSource(element.Id.Value, label, [], double.NaN, double.NaN);
        }

        // A room's boundary is flat at its level; its height comes from the bounding box.
        var minZ = points.Min(p => p.Z);
        var maxZ = points.Max(p => p.Z);
        if (element is SpatialElement && box is not null)
        {
            minZ = Math.Min(minZ, box.Min.Z);
            maxZ = Math.Max(maxZ, box.Max.Z);
        }

        return new BoxSource(element.Id.Value, label, points.Select(p => p.ToPoint2()).ToList(), minZ, maxZ);
    }

    /// <summary>The corners of the element's bounding box in <paramref name="view"/> (model-wide when null), or none.</summary>
    public static IReadOnlyList<Point3> Corners(Element element, View? view = null)
    {
        ArgumentNullException.ThrowIfNull(element);
        var box = element.get_BoundingBox(view);
        return box is null ? [] : box.Corners().Select(c => c.ToPoint3()).ToList();
    }

    /// <summary>Vertices of the element's geometry (instances resolved, curves tessellated), in model coordinates.</summary>
    public static List<XYZ> GeometryPoints(Element element)
    {
        ArgumentNullException.ThrowIfNull(element);
        var points = new List<XYZ>();
        var geometry = element.get_Geometry(GeometryOptions);
        if (geometry is not null)
        {
            Collect(geometry, points);
        }

        return points;
    }

    private static List<XYZ> BoundaryPoints(SpatialElement spatial)
    {
        var points = new List<XYZ>();
        var options = new SpatialElementBoundaryOptions { SpatialElementBoundaryLocation = SpatialElementBoundaryLocation.Finish };
        var loops = spatial.GetBoundarySegments(options);
        if (loops is null)
        {
            return points; // Unplaced or not enclosed.
        }

        foreach (var loop in loops)
        {
            foreach (var segment in loop)
            {
                points.AddRange(segment.GetCurve().Tessellate());
            }
        }

        return points;
    }

    private static void Collect(GeometryElement geometry, List<XYZ> points)
    {
        foreach (var item in geometry)
        {
            switch (item)
            {
                case GeometryInstance instance:
                    // Already transformed into model coordinates.
                    Collect(instance.GetInstanceGeometry(), points);
                    break;
                case Solid solid when solid.Edges.Size > 0:
                    foreach (Edge edge in solid.Edges)
                    {
                        points.AddRange(edge.Tessellate());
                    }

                    break;
                case Mesh mesh:
                    points.AddRange(mesh.Vertices);
                    break;
                case Curve curve:
                    points.AddRange(curve.Tessellate());
                    break;
                case PolyLine polyLine:
                    points.AddRange(polyLine.GetCoordinates());
                    break;
                case Point point:
                    points.Add(point.Coord);
                    break;
                default:
                    break;
            }
        }
    }
}
