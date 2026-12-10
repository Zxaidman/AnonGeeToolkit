using AnonGee.Core.Diagnostics;
using AnonGee.Core.Dimensions;
using AnonGee.Core.Geometry2D;
using AnonGee.Core.Units;
using Autodesk.Revit.DB;

namespace AnonGee.Revit.Annotation;

/// <summary>
/// Places dimensions in one view: an element's own extents, or strings across parallel grids
/// or levels. Call inside an open transaction. Shared by AutoDIM and Tag and Annotate.
/// </summary>
/// <remarks>
/// Ported from <c>Action.stack/AutoDIM.pushbutton</c> (moved out of Features.Essentials in
/// 3.1.0 so every annotation tool places dimensions the same way). Extents are measured along the element's
/// own orientation (family transform, wall direction; world axes for floors and other
/// sketch-based elements), on whichever of those axes lie in the view plane. Placement per
/// category is in <see cref="SelfDimensionRules"/>.
/// </remarks>
public sealed class SelfDimensioner
{
    private static readonly double Offset = Length.MmToFeet(SelfDimensionRules.OffsetMm);
    private static readonly double LineMargin = Length.MmToFeet(SelfDimensionRules.LineMarginMm);

    private readonly Document _document;
    private readonly View _view;
    private readonly XYZ _normal;

    /// <summary>Creates a dimensioner for <paramref name="view"/>.</summary>
    public SelfDimensioner(Document document, View view)
    {
        _document = document ?? throw new ArgumentNullException(nameof(document));
        _view = view ?? throw new ArgumentNullException(nameof(view));
        _normal = view.ViewDirection.Normalize();
    }

    /// <summary>Dimensions <paramref name="element"/>'s in-plane extents.</summary>
    /// <returns>How many dimensions were placed, and why none were when that is 0.</returns>
    public (int Count, string? Note) DimensionElement(Element element)
    {
        ArgumentNullException.ThrowIfNull(element);
        var faces = PlanarFaces(element);
        if (faces.Count == 0)
        {
            return (0, "no planar faces");
        }

        var axes = Frame(element).Where(a => SelfDimensionRules.IsInViewPlane(a.Normalize().DotProduct(_normal))).ToList();
        if (axes.Count == 0)
        {
            return (0, "no element axis lies in the view plane");
        }

        var specs = new List<(XYZ Axis, double Extent, PlanarFace Low, PlanarFace High)>();
        foreach (var axis in axes)
        {
            if (ExtremeFaces(faces, axis) is { } pair)
            {
                var extent = Math.Abs(pair.High.Origin.Subtract(pair.Low.Origin).DotProduct(axis.Normalize()));
                specs.Add((axis, extent, pair.Low, pair.High));
            }
        }

        if (specs.Count == 0)
        {
            return (0, "no dimensionable face pairs");
        }

        var (mode, placement) = SelfDimensionRules.Classify(SubjectOf(element));
        if (mode == DimensionAxes.WidthOnly)
        {
            specs = [specs.MinBy(s => s.Extent)]; // The shorter axis is the width.
        }

        var center = BoxCenter(element);
        var created = 0;
        foreach (var (axis, extent, low, high) in specs)
        {
            var side = _normal.CrossProduct(axis).Normalize();
            var halfSide = ExtentAlong(faces, element, side) * 0.5;
            var offset = SelfDimensionRules.SideOffset(placement, halfSide, Offset);
            var references = new ReferenceArray();
            references.Append(low.Reference);
            references.Append(high.Reference);
            try
            {
                var line = DimensionLine(center, axis, (extent * 0.5) + LineMargin, side, offset);
                _document.Create.NewDimension(_view, line, references);
                created++;
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException ex)
            {
                FileLog.Info($"Dimension on {element.Id.Value} failed: {ex.Message}");
            }
        }

        return (created, created > 0 ? null : "no dimension could be placed");
    }

    /// <summary>Chains one dimension across 2+ parallel grids or levels, near their far ends (AutoDIM's rule).</summary>
    public (int Count, string? Note) DimensionDatums(IEnumerable<DatumPlane> datums) =>
        DimensionDatums(datums, DatumStringOptions.Default);

    /// <summary>
    /// Places dimension strings across 2+ parallel grids or levels: a chain through every datum
    /// near one or both ends and, when asked and there are 3 or more, an overall string outside it.
    /// </summary>
    /// <returns>How many dimensions were placed, and why none (or not all) were.</returns>
    public (int Count, string? Note) DimensionDatums(IEnumerable<DatumPlane> datums, DatumStringOptions options)
    {
        ArgumentNullException.ThrowIfNull(datums);
        ArgumentNullException.ThrowIfNull(options);
        var origin = _view.Origin;
        var items = new List<(DatumPlane Datum, XYZ Start, XYZ End, XYZ Direction)>();
        foreach (var datum in datums)
        {
            if (CurveInView(datum) is Line line)
            {
                var p0 = line.GetEndPoint(0);
                var p1 = line.GetEndPoint(1);
                items.Add((datum, p0, p1, p1.Subtract(p0).Normalize()));
            }
        }

        if (items.Count < 2)
        {
            return (0, "need 2+ straight datums that are visible in this view");
        }

        var along = items[0].Direction;
        if (items.Any(i => !SelfDimensionRules.IsParallel(i.Direction.DotProduct(along))))
        {
            return (0, "selected datums are not all parallel");
        }

        var across = _normal.CrossProduct(along).Normalize();

        // Along the datums: pulled inward from the end points.
        var ends = items.SelectMany(i => new[] { i.Start.Subtract(origin).DotProduct(along), i.End.Subtract(origin).DotProduct(along) }).ToList();
        var midpoint = (ends.Min() + ends.Max()) * 0.5;
        var positions = DatumDimensionRules.StringPositions(ends, options.Inset, options.BothEnds);

        items = items.OrderBy(i => i.Start.Subtract(origin).DotProduct(across)).ToList();
        var uFirst = items[0].Start.Subtract(origin).DotProduct(across);
        var uLast = items[^1].Start.Subtract(origin).DotProduct(across);
        var chain = new ReferenceArray();
        foreach (var item in items)
        {
            chain.Append(new Reference(item.Datum));
        }

        var overall = new ReferenceArray();
        overall.Append(new Reference(items[0].Datum));
        overall.Append(new Reference(items[^1].Datum));
        var wantsOverall = options.Overall && DatumDimensionRules.WantsOverall(items.Count);

        var placed = 0;
        string? note = null;
        foreach (var v in positions)
        {
            Count(Place(chain, v));
            if (wantsOverall)
            {
                Count(Place(overall, DatumDimensionRules.OverallPosition(v, midpoint, options.OverallGap)));
            }
        }

        return (placed, note);

        void Count(string? failure)
        {
            if (failure is null)
            {
                placed++;
            }
            else
            {
                note = failure;
            }
        }

        string? Place(ReferenceArray references, double v)
        {
            try
            {
                var start = origin.Add(across.Multiply(uFirst)).Add(along.Multiply(v));
                var end = origin.Add(across.Multiply(uLast)).Add(along.Multiply(v));
                _document.Create.NewDimension(_view, Line.CreateBound(start, end), references);
                return null;
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException ex)
            {
                return $"datum dimension failed: {ex.Message}";
            }
        }
    }

    /// <summary>
    /// Splits <paramref name="datums"/> into groups of parallel, straight datums visible in this
    /// view, so each group can get its own strings. Curved datums are left out.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<DatumPlane>> GroupParallel(IEnumerable<DatumPlane> datums)
    {
        ArgumentNullException.ThrowIfNull(datums);
        var straight = new List<(DatumPlane Datum, Point2 Direction)>();
        foreach (var datum in datums)
        {
            if (CurveInView(datum) is Line line)
            {
                var d = line.Direction;
                straight.Add((datum, new Point2(d.DotProduct(_view.RightDirection), d.DotProduct(_view.UpDirection))));
            }
        }

        return DatumDimensionRules.GroupParallel(straight.Select(s => s.Direction).ToList())
            .Select(g => (IReadOnlyList<DatumPlane>)g.Select(i => straight[i].Datum).ToList())
            .ToList();
    }

    private static DimensionSubject SubjectOf(Element element)
    {
        if (element is Wall)
        {
            return DimensionSubject.Wall;
        }

        return element.Category?.BuiltInCategory switch
        {
            BuiltInCategory.OST_StructuralFraming => DimensionSubject.Framing,
            BuiltInCategory.OST_Floors or BuiltInCategory.OST_StructuralFoundation => DimensionSubject.Slab,
            _ => DimensionSubject.Other,
        };
    }

    /// <summary>Unit vectors of the element's own orientation.</summary>
    private static XYZ[] Frame(Element element)
    {
        if (element is FamilyInstance instance)
        {
            var t = instance.GetTransform();
            return [t.BasisX.Normalize(), t.BasisY.Normalize(), t.BasisZ.Normalize()];
        }

        if (element is Wall wall && wall.Location is LocationCurve location)
        {
            var c = location.Curve;
            var x = c.GetEndPoint(1).Subtract(c.GetEndPoint(0)).Normalize();
            var y = wall.Orientation.Normalize();
            return [x, y, x.CrossProduct(y).Normalize()];
        }

        // Floors, slabs, sketch-based elements: no clean local frame, so world axes.
        return [XYZ.BasisX, XYZ.BasisY, XYZ.BasisZ];
    }

    /// <summary>Planar faces that carry a reference a dimension can use.</summary>
    private static List<PlanarFace> PlanarFaces(Element element)
    {
        var options = new Options { ComputeReferences = true, IncludeNonVisibleObjects = false };
        var result = new List<PlanarFace>();
        if (element.get_Geometry(options) is not { } root)
        {
            return result;
        }

        var stack = new Stack<GeometryElement>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            foreach (var geometry in stack.Pop())
            {
                if (geometry is Solid { Faces.Size: > 0 } solid)
                {
                    result.AddRange(solid.Faces.OfType<PlanarFace>().Where(f => f.Reference is not null));
                }
                else if (geometry is GeometryInstance instance && instance.GetInstanceGeometry() is { } nested)
                {
                    stack.Push(nested);
                }
            }
        }

        return result;
    }

    /// <summary>The two outermost faces whose normal is parallel to <paramref name="axis"/>.</summary>
    private static (PlanarFace Low, PlanarFace High)? ExtremeFaces(List<PlanarFace> faces, XYZ axis)
    {
        var a = axis.Normalize();
        var matched = faces
            .Where(f => SelfDimensionRules.IsParallel(f.FaceNormal.Normalize().DotProduct(a)))
            .Select(f => (Position: f.Origin.DotProduct(a), Face: f))
            .OrderBy(m => m.Position)
            .ToList();
        if (matched.Count < 2 || Math.Abs(matched[^1].Position - matched[0].Position) < 1e-6)
        {
            return null;
        }

        return (matched[0].Face, matched[^1].Face);
    }

    /// <summary>Element size along <paramref name="direction"/>: from faces if possible, else the bounding box.</summary>
    private double ExtentAlong(List<PlanarFace> faces, Element element, XYZ direction)
    {
        var d = direction.Normalize();
        if (ExtremeFaces(faces, d) is { } pair)
        {
            return Math.Abs(pair.High.Origin.Subtract(pair.Low.Origin).DotProduct(d));
        }

        if (Box(element) is not { } box)
        {
            return 0.0;
        }

        var positions = new List<double>(8);
        foreach (var x in new[] { box.Min.X, box.Max.X })
        {
            foreach (var y in new[] { box.Min.Y, box.Max.Y })
            {
                foreach (var z in new[] { box.Min.Z, box.Max.Z })
                {
                    positions.Add(new XYZ(x, y, z).DotProduct(d));
                }
            }
        }

        return positions.Max() - positions.Min();
    }

    private BoundingBoxXYZ? Box(Element element) => element.get_BoundingBox(null) ?? element.get_BoundingBox(_view);

    private XYZ BoxCenter(Element element) =>
        Box(element) is { } box ? box.Min.Add(box.Max).Multiply(0.5) : XYZ.Zero;

    /// <summary>A line parallel to <paramref name="axis"/> through the centre (projected onto the view plane), shifted sideways.</summary>
    private Line DimensionLine(XYZ center, XYZ axis, double halfLength, XYZ side, double offset)
    {
        var a = axis.Normalize();
        var distance = center.Subtract(_view.Origin).DotProduct(_normal);
        var c = center.Subtract(_normal.Multiply(distance));
        var shift = side.Multiply(offset);
        return Line.CreateBound(c.Subtract(a.Multiply(halfLength)).Add(shift), c.Add(a.Multiply(halfLength)).Add(shift));
    }

    /// <summary>The datum's line as this view shows it; a grid's own curve when that fails.</summary>
    private Curve? CurveInView(DatumPlane datum)
    {
        try
        {
            var curves = datum.GetCurvesInView(DatumExtentType.Model, _view);
            if (curves is { Count: > 0 })
            {
                return curves[0];
            }
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            FileLog.Info($"Datum {datum.Id.Value} has no curve in this view: {ex.Message}");
        }

        return datum is Grid grid ? grid.Curve : null;
    }
}
