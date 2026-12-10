using AnonGee.Core.Diagnostics;
using AnonGee.Core.Geometry2D;
using Autodesk.Revit.DB;

namespace AnonGee.Features.Structural.DrawFloor;

/// <summary>
/// Reads the plan footprint of beams and columns as segments: the extrusion base of every
/// solid, tessellated, with arcs remembered in a <see cref="CurveSourceTable"/>.
/// </summary>
/// <remarks>
/// <para>Ported from Draw Floor 1.4.1 (<c>FootprintReader</c>, <c>exact_footprint</c>).</para>
/// <para>
/// Geometry is read at the active view's detail level (1.3.0 fix): Medium returns a slimmer
/// solid than Fine for some families, which put slab edges inside beams instead of on their
/// faces. Coarse draws framing as a stick with no solid, so Fine stands in for it.
/// </para>
/// <para>
/// Speed: instances of one symbol with the same size and flip state share a footprint
/// template in local coordinates; only the first is read exactly. A failed read is never
/// cached (1.2.0 cached empties and blanked every sibling), and footprints with arcs are
/// never shared because an arc source is tied to an absolute centre.
/// </para>
/// </remarks>
internal sealed class FootprintReader
{
    private const double ZAlignTolerance = 1.0e-6;

    private static readonly Plane PlanPlane = Plane.CreateByNormalAndOrigin(XYZ.BasisZ, XYZ.Zero);

    private readonly CurveSourceTable _sources;
    private readonly ViewDetailLevel _detail;
    private readonly double _shortCurve;
    private readonly bool _useTemplates;
    private readonly Dictionary<TemplateKey, List<Segment2>> _templates = [];

    /// <summary>Creates a reader that records arcs in <paramref name="sources"/>.</summary>
    public FootprintReader(CurveSourceTable sources, ViewDetailLevel detail, double shortCurve, bool useTemplates = true)
    {
        _sources = sources;
        _detail = detail;
        _shortCurve = shortCurve;
        _useTemplates = useTemplates;
    }

    /// <summary>Elements read from their own geometry.</summary>
    public int ExactReads { get; private set; }

    /// <summary>Elements that reused a sibling's footprint.</summary>
    public int TemplateHits { get; private set; }

    /// <summary>Elements with no usable solid.</summary>
    public int NoGeometry { get; private set; }

    /// <summary>The detail level a view's geometry should be read at.</summary>
    public static ViewDetailLevel DetailFor(View view)
    {
        ArgumentNullException.ThrowIfNull(view);
        var detail = view.DetailLevel;
        return detail is ViewDetailLevel.Coarse or ViewDetailLevel.Undefined ? ViewDetailLevel.Fine : detail;
    }

    /// <summary>The footprint segments of <paramref name="element"/>, in model coordinates (feet).</summary>
    public IReadOnlyList<Segment2> Read(Element element)
    {
        ArgumentNullException.ThrowIfNull(element);
        Transform? transform = null;
        TemplateKey? key = null;
        if (_useTemplates && element is FamilyInstance instance)
        {
            transform = instance.GetTransform();
            if (Math.Abs(Math.Abs(transform.BasisZ.Z) - 1.0) < ZAlignTolerance)
            {
                key = TemplateKey.Of(instance);
            }
        }

        if (key is { } k && transform is not null && _templates.TryGetValue(k, out var cached))
        {
            TemplateHits++;
            return ToModel(transform, cached);
        }

        ExactReads++;
        var segments = ExactFootprint(element);
        if (segments.Count == 0)
        {
            NoGeometry++;
            return segments; // Deliberately not cached.
        }

        if (key is { } newKey && transform is not null && segments.All(s => !_sources.IsArc(s.Source)))
        {
            _templates[newKey] = ToLocal(transform, segments);
        }

        return segments;
    }

    private List<Segment2> ExactFootprint(Element element)
    {
        var segments = FootprintAt(element, _detail);
        if (segments.Count == 0 && _detail != ViewDetailLevel.Fine)
        {
            segments = FootprintAt(element, ViewDetailLevel.Fine);
        }

        return segments;
    }

    private List<Segment2> FootprintAt(Element element, ViewDetailLevel detail)
    {
        var segments = new List<Segment2>();
        var options = new Options { ComputeReferences = false, IncludeNonVisibleObjects = false, DetailLevel = detail };
        var geometry = element.get_Geometry(options);
        foreach (var solid in Solids(geometry))
        {
            ExtrusionAnalyzer? analyzer = null;
            Face baseFace;
            try
            {
                analyzer = ExtrusionAnalyzer.Create(solid, PlanPlane, XYZ.BasisZ);
                baseFace = analyzer.GetExtrusionBase();
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException ex)
            {
                analyzer?.Dispose();
                // Not an extrusion along Z (a sloped or swept member); the other solids may still be.
                FileLog.Info($"Draw Floor: no plan footprint for a solid of {element.Id.Value}: {ex.Message}");
                continue;
            }

            // The base face belongs to the analyzer: read it completely before disposing it.
            using (analyzer)
            {
                foreach (var loop in baseFace.GetEdgesAsCurveLoops())
                {
                    foreach (var curve in loop)
                    {
                        var source = curve is Arc arc ? _sources.AddArc(arc.Center.X, arc.Center.Y, arc.Radius) : CurveSourceTable.Line;
                        var points = curve.Tessellate();
                        for (var i = 0; i < points.Count - 1; i++)
                        {
                            if (points[i].DistanceTo(points[i + 1]) > _shortCurve)
                            {
                                segments.Add(new Segment2(new Point2(points[i].X, points[i].Y), new Point2(points[i + 1].X, points[i + 1].Y), source));
                            }
                        }
                    }
                }
            }
        }

        return segments;
    }

    private static IEnumerable<Solid> Solids(GeometryElement? geometry)
    {
        if (geometry is null)
        {
            yield break;
        }

        foreach (var item in geometry)
        {
            if (item is Solid { Volume: > 1.0e-6 } solid && solid.Faces.Size > 0)
            {
                yield return solid;
            }
            else if (item is GeometryInstance instance)
            {
                foreach (var inner in Solids(instance.GetInstanceGeometry()))
                {
                    yield return inner;
                }
            }
        }
    }

    private static List<Segment2> ToLocal(Transform transform, IEnumerable<Segment2> segments)
    {
        var inverse = transform.Inverse;
        return segments.Select(s => new Segment2(Apply(inverse, s.A), Apply(inverse, s.B), s.Source)).ToList();
    }

    /// <summary>
    /// Places a template. An arc source is tied to a fixed centre, so a moved copy cannot reuse
    /// it: the shape is kept, the arc identity dropped.
    /// </summary>
    private static List<Segment2> ToModel(Transform transform, IEnumerable<Segment2> local) =>
        local.Select(s => new Segment2(Apply(transform, s.A), Apply(transform, s.B), CurveSourceTable.Line)).ToList();

    private static Point2 Apply(Transform transform, Point2 point)
    {
        var p = transform.OfPoint(new XYZ(point.X, point.Y, 0.0));
        return new Point2(p.X, p.Y);
    }

    /// <summary>Instances with equal keys have the same footprint in their own coordinates.</summary>
    private readonly record struct TemplateKey(long SymbolId, double SizeX, double SizeY, double SizeZ, bool Mirrored, bool HandFlipped, bool FacingFlipped)
    {
        public static TemplateKey? Of(FamilyInstance instance)
        {
            var symbol = instance.Symbol;
            var box = instance.get_BoundingBox(null);
            if (symbol is null || box is null)
            {
                return null;
            }

            return new TemplateKey(
                symbol.Id.Value,
                Math.Round(box.Max.X - box.Min.X, 4),
                Math.Round(box.Max.Y - box.Min.Y, 4),
                Math.Round(box.Max.Z - box.Min.Z, 4),
                instance.Mirrored,
                instance.HandFlipped,
                instance.FacingFlipped);
        }
    }
}
