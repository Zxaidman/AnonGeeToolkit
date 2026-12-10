using AnonGee.Core.DistanceRounding;
using AnonGee.Core.Geometry2D;
using Autodesk.Revit.DB;

namespace AnonGee.Features.Structural.RoundElementDist;

/// <summary>
/// How Round Element Distance reads an element: the directions it can be measured along, its
/// extent along an axis, its reference point, and whether it may move at all.
/// </summary>
/// <remarks>Ported from RoundElementDist 1.1.0 (<c>element_normals</c>, <c>element_scalars</c>, <c>wall_core_scalars</c>, <c>skip_reason</c>).</remarks>
internal static class ElementMeasure
{
    private static readonly Point2[] BothAxes = [new(1, 0), new(0, 1)];

    /// <summary>
    /// Candidate in-plan normals: one for a wall or grid (perpendicular to its line), two for a
    /// family instance (its X and Y axes, so a column joins both of its runs), else the model axes.
    /// </summary>
    public static IReadOnlyList<Point2> Normals(Element element)
    {
        switch (element)
        {
            case Wall { Location: LocationCurve wallLine }:
                return LineNormal(wallLine.Curve);
            case Grid grid:
                return LineNormal(grid.Curve);
            case FamilyInstance instance:
                var transform = instance.GetTransform();
                return new[] { transform.BasisX, transform.BasisY }
                    .Select(b => new Point2(b.X, b.Y))
                    .Where(b => b.Length > 1e-9)
                    .Select(b => b * (1.0 / b.Length))
                    .ToList();
            default:
                return BothAxes;
        }
    }

    /// <summary>
    /// Faces and centre of <paramref name="element"/> projected on <paramref name="axis"/>, in feet;
    /// null when it has no readable geometry.
    /// </summary>
    public static AxisSpan? Span(Element element, XYZ axis)
    {
        if (element is Wall wall)
        {
            return WallCoreSpan(wall, axis);
        }

        if (element is Grid grid)
        {
            return AxisSpan.At(grid.Curve.Evaluate(0.5, true).DotProduct(axis));
        }

        double? low = null, high = null;
        foreach (var solid in Solids(element))
        {
            foreach (Edge edge in solid.Edges)
            {
                foreach (var point in edge.Tessellate())
                {
                    var d = point.DotProduct(axis);
                    low = low is null ? d : Math.Min(low.Value, d);
                    high = high is null ? d : Math.Max(high.Value, d);
                }
            }
        }

        double? centre = element.Location switch
        {
            LocationPoint { Point: { } point } => point.DotProduct(axis),
            LocationCurve { Curve: { } curve } => curve.Evaluate(0.5, true).DotProduct(axis),
            _ => null,
        };

        if (low is null || high is null)
        {
            var box = element.get_BoundingBox(null);
            if (box is not null)
            {
                var projections = Corners(box).Select(c => c.DotProduct(axis)).ToList();
                low = projections.Min();
                high = projections.Max();
            }
        }

        if (low is null || high is null)
        {
            return centre is { } only ? AxisSpan.At(only) : null;
        }

        return new AxisSpan(low.Value, high.Value, centre ?? ((low.Value + high.Value) / 2.0));
    }

    /// <summary>The element's reference point: location point, middle of its location line, or box centre.</summary>
    public static XYZ Point(Element element) => element.Location switch
    {
        LocationPoint { Point: { } point } => point,
        LocationCurve { Curve: { } curve } => curve.Evaluate(0.5, true),
        _ => element.get_BoundingBox(null) is { } box ? (box.Min + box.Max) * 0.5 : XYZ.Zero,
    };

    /// <summary>Why the element must not move, or null when it may.</summary>
    public static string? SkipReason(Element element)
    {
        if (element.Document.IsLinked)
        {
            return "in a linked model";
        }

        if (element.Pinned)
        {
            return "pinned";
        }

        if (element.GroupId != ElementId.InvalidElementId)
        {
            return "inside a group";
        }

        if (element is Level)
        {
            return "level (not planar)";
        }

        if (element is Wall wall)
        {
            if (wall.IsStackedWall || wall.IsStackedWallMember)
            {
                return "stacked wall";
            }

            if (wall.CurtainGrid is not null)
            {
                return "curtain wall";
            }
        }

        return null;
    }

    /// <summary>Elements joined to <paramref name="element"/>: geometry joins, plus wall end joins.</summary>
    public static IEnumerable<long> JoinedNeighbours(Element element)
    {
        var ids = new HashSet<long>();
        foreach (var id in JoinGeometryUtils.GetJoinedElements(element.Document, element))
        {
            ids.Add(id.Value);
        }

        if (element is Wall { Location: LocationCurve line })
        {
            for (var end = 0; end <= 1; end++)
            {
                foreach (Element other in line.get_ElementsAtJoin(end))
                {
                    ids.Add(other.Id.Value);
                }
            }
        }

        ids.Remove(element.Id.Value);
        return ids;
    }

    /// <summary>
    /// A reference through the element's centre across <paramref name="axis"/>, for a dimension;
    /// null when the element has none.
    /// </summary>
    public static Reference? CentreReference(Element element, XYZ axis)
    {
        switch (element)
        {
            case Grid or Wall:
                return new Reference(element);
            case FamilyInstance instance:
                var transform = instance.GetTransform();
                var alongX = Math.Abs(transform.BasisX.DotProduct(axis)) >= Math.Abs(transform.BasisY.DotProduct(axis));
                var references = instance.GetReferences(alongX ? FamilyInstanceReferenceType.CenterLeftRight : FamilyInstanceReferenceType.CenterFrontBack);
                return references.Count > 0 ? references[0] : null;
            default:
                return null;
        }
    }

    private static List<Point2> LineNormal(Curve curve)
    {
        var direction = curve.GetEndPoint(1) - curve.GetEndPoint(0);
        var flat = new Point2(direction.X, direction.Y);
        if (flat.Length < 1e-9)
        {
            return [];
        }

        flat *= 1.0 / flat.Length;
        return [new Point2(-flat.Y, flat.X)];
    }

    /// <summary>
    /// Core faces and core centreline of a wall from its compound structure, never from its
    /// solid: a wall's solid is cut by joins with columns and other walls.
    /// </summary>
    private static AxisSpan? WallCoreSpan(Wall wall, XYZ axis)
    {
        if (wall.Location is not LocationCurve { Curve: { } curve } || wall.Width <= 0)
        {
            return null;
        }

        var point = curve.Evaluate(0.5, true);
        var orientation = wall.Orientation;
        var width = wall.Width;
        double coreStart = 0, coreEnd = width;
        var structure = wall.WallType.GetCompoundStructure();
        if (structure is not null && structure.LayerCount > 0)
        {
            // -1 means "no core": measure the whole wall then.
            var first = Math.Max(0, structure.GetFirstCoreLayerIndex());
            var last = structure.GetLastCoreLayerIndex() is var l and >= 0 ? l : structure.LayerCount - 1;
            coreStart = Enumerable.Range(0, first).Sum(structure.GetLayerWidth);
            coreEnd = Enumerable.Range(0, last + 1).Sum(structure.GetLayerWidth);
        }

        var coreMid = (coreStart + coreEnd) / 2.0;

        // Distance from the exterior finish face to the location line.
        var offset = wall.get_Parameter(BuiltInParameter.WALL_KEY_REF_PARAM)?.AsInteger() switch
        {
            1 => coreMid, // core centreline
            2 => 0.0, // finish face: exterior
            3 => width, // finish face: interior
            4 => coreStart, // core face: exterior
            5 => coreEnd, // core face: interior
            _ => width / 2.0, // wall centreline
        };

        var exterior = (point + (orientation * (offset - coreStart))).DotProduct(axis);
        var interior = (point + (orientation * (offset - coreEnd))).DotProduct(axis);
        var middle = (point + (orientation * (offset - coreMid))).DotProduct(axis);
        return new AxisSpan(Math.Min(exterior, interior), Math.Max(exterior, interior), middle);
    }

    /// <summary>Instance geometry first: it is uncut, while top-level solids are trimmed where the element lost a join.</summary>
    private static List<Solid> Solids(Element element)
    {
        var options = new Options { ComputeReferences = true, IncludeNonVisibleObjects = false, DetailLevel = ViewDetailLevel.Fine };
        var topLevel = new List<Solid>();
        var instance = new List<Solid>();
        var geometry = element.get_Geometry(options);
        if (geometry is null)
        {
            return topLevel;
        }

        foreach (var item in geometry)
        {
            if (item is Solid { Volume: > 1e-9 } solid)
            {
                topLevel.Add(solid);
            }
            else if (item is GeometryInstance nested)
            {
                instance.AddRange(nested.GetInstanceGeometry().OfType<Solid>().Where(s => s.Volume > 1e-9));
            }
        }

        return instance.Count > 0 ? instance : topLevel;
    }

    private static IEnumerable<XYZ> Corners(BoundingBoxXYZ box)
    {
        foreach (var x in new[] { box.Min.X, box.Max.X })
        {
            foreach (var y in new[] { box.Min.Y, box.Max.Y })
            {
                foreach (var z in new[] { box.Min.Z, box.Max.Z })
                {
                    var corner = new XYZ(x, y, z);
                    yield return box.Transform is { } t ? t.OfPoint(corner) : corner;
                }
            }
        }
    }
}
