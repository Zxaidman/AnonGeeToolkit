using AnonGee.Core.Diagnostics;
using Autodesk.Revit.DB;

namespace AnonGee.Features.Structural.ConvertFloor;

/// <summary>Slab shape editor state as plain data: vertex offsets and creases relative to the sketch plane.</summary>
/// <param name="Vertices">(x, y, dz) of every shape vertex, ft.</param>
/// <param name="Creases">End points (x, y, dz) of every crease, ft.</param>
internal sealed record ShapeEdits(IReadOnlyList<(double X, double Y, double Dz)> Vertices, IReadOnlyList<((double X, double Y, double Dz) A, (double X, double Y, double Dz) B)> Creases);

/// <summary>Reads everything a conversion must replay off a source slab.</summary>
/// <remarks>Ported from Convert Slab 1.4.1 (geometry / sketch reading, dependents, joins).</remarks>
internal static class SlabReader
{
    /// <summary>End points closer than this (ft) join when ordering loop curves.</summary>
    private const double PointTolerance = 1e-6;

    /// <summary>XY distance (ft) under which two shape vertices are the same.</summary>
    private const double XyTolerance = 1e-4;


    /// <summary>The slab's sketch, or null when it has none the API can reach.</summary>
    public static Sketch? SketchOf(Floor floor)
    {
        var document = floor.Document;
        if (floor.SketchId != ElementId.InvalidElementId && document.GetElement(floor.SketchId) is Sketch sketch)
        {
            return sketch;
        }

        return floor.GetDependentElements(new ElementClassFilter(typeof(Sketch)))
            .Select(document.GetElement)
            .OfType<Sketch>()
            .FirstOrDefault();
    }

    /// <summary>The sketch's closed loops (boundary and sketched openings) and their elevation; the slope arrow is left out.</summary>
    /// <exception cref="System.InvalidOperationException">The sketch is open, unorderable or not horizontal.</exception>
    public static (List<CurveLoop> Loops, double BaseZ) ReadProfile(Sketch sketch)
    {
        var loops = new List<CurveLoop>();
        double? baseZ = null;
        foreach (CurveArray array in sketch.Profile)
        {
            var curves = array.Cast<Curve>().ToList();
            if (curves.Count == 0)
            {
                continue;
            }

            // A single open curve is the slope arrow leaking into the profile.
            if (curves.Count == 1 && curves[0].GetEndPoint(0).DistanceTo(curves[0].GetEndPoint(1)) > PointTolerance)
            {
                continue;
            }

            var loop = OrderLoop(curves);
            foreach (var curve in loop)
            {
                foreach (var z in new[] { curve.GetEndPoint(0).Z, curve.GetEndPoint(1).Z })
                {
                    if (baseZ is null)
                    {
                        baseZ = z;
                    }
                    else if (Math.Abs(z - baseZ.Value) > 1e-5)
                    {
                        throw new InvalidOperationException("sketch is not horizontal");
                    }
                }
            }

            loops.Add(loop);
        }

        if (loops.Count == 0)
        {
            throw new InvalidOperationException("no closed boundary found in sketch");
        }

        return (loops, baseZ ?? 0.0);
    }

    /// <summary>The slope arrow: the only sketch line carrying the "Specify" (slope or offset) parameter.</summary>
    public static Line? SlopeArrow(Sketch sketch)
    {
        var document = sketch.Document;
        foreach (var id in sketch.GetAllElements())
        {
            if (document.GetElement(id) is CurveElement element
                && element.get_Parameter(BuiltInParameter.SPECIFY_SLOPE_OR_OFFSET) is not null
                && element.GeometryCurve is Line line)
            {
                return line;
            }
        }

        return null;
    }

    /// <summary>The slab shape editor's state, or null when the slab has no shape edits.</summary>
    public static ShapeEdits? ReadShapeEdits(Floor floor, double baseZ)
    {
        var editor = floor.GetSlabShapeEditor();
        if (editor is null || !editor.IsEnabled)
        {
            return null;
        }

        var vertices = new List<(double, double, double)>();
        foreach (SlabShapeVertex vertex in editor.SlabShapeVertices)
        {
            var p = vertex.Position;
            vertices.Add((p.X, p.Y, p.Z - baseZ));
        }

        var creases = new List<((double, double, double), (double, double, double))>();
        foreach (SlabShapeCrease crease in editor.SlabShapeCreases)
        {
            var a = crease.Curve.GetEndPoint(0);
            var b = crease.Curve.GetEndPoint(1);
            creases.Add(((a.X, a.Y, a.Z - baseZ), (b.X, b.Y, b.Z - baseZ)));
        }

        return vertices.Count == 0 ? null : new ShapeEdits(vertices, creases);
    }

    /// <summary>Replays vertex offsets, added points and creases on the new slab; returns a note when only part of it took.</summary>
    public static string? ApplyShapeEdits(Floor floor, ShapeEdits? edits, double baseZ)
    {
        if (edits is null)
        {
            return null;
        }

        var document = floor.Document;
        var editor = floor.GetSlabShapeEditor();
        if (editor is null)
        {
            return "target has no slab shape editor";
        }

        editor.Enable();
        document.Regenerate();
        var problems = new List<string>();
        foreach (var (x, y, dz) in edits.Vertices)
        {
            try
            {
                var match = Vertex(editor, x, y);
                if (match is not null)
                {
                    if (Math.Abs(dz) > 1e-9)
                    {
                        editor.ModifySubElement(match, dz);
                    }
                }
                else
                {
                    editor.AddPoint(new XYZ(x, y, baseZ + dz));
                }

                document.Regenerate();
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException ex)
            {
                problems.Add(ex.Message);
            }
        }

        foreach (var (a, b) in edits.Creases)
        {
            try
            {
                if (Vertex(editor, a.X, a.Y) is { } va && Vertex(editor, b.X, b.Y) is { } vb)
                {
                    editor.AddSplitLine(va, vb);
                    document.Regenerate();
                }
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException ex)
            {
                // A crease that already exists from the boundary is refused; the shape is still right.
                FileLog.Info($"Convert Floor: crease not replayed: {ex.Message}");
            }
        }

        return problems.Count == 0 ? null : string.Join("; ", problems.Take(2));
    }




    /// <summary>Boundary curves of the slab's Opening elements, copied so they outlive the source.</summary>
    public static List<CurveArray> ReadOpenings(Document document, IEnumerable<ElementId> ids)
    {
        var result = new List<CurveArray>();
        foreach (var id in ids)
        {
            if (document.GetElement(id) is not Opening { BoundaryCurves: { Size: > 0 } curves })
            {
                continue;
            }

            var copy = new CurveArray();
            foreach (Curve curve in curves)
            {
                copy.Append(curve.Clone());
            }

            result.Add(copy);
        }

        return result;
    }

    /// <summary>Head-to-tail order for an unordered bag of curves, reversing curves as needed.</summary>
    /// <exception cref="System.InvalidOperationException">The curves do not close.</exception>
    private static CurveLoop OrderLoop(List<Curve> curves)
    {
        var remaining = new List<Curve>(curves);
        var loop = new CurveLoop();
        var current = remaining[0];
        remaining.RemoveAt(0);
        loop.Append(current);
        var end = current.GetEndPoint(1);
        while (remaining.Count > 0)
        {
            var index = remaining.FindIndex(c => c.GetEndPoint(0).DistanceTo(end) < PointTolerance || c.GetEndPoint(1).DistanceTo(end) < PointTolerance);
            if (index < 0)
            {
                throw new InvalidOperationException("sketch loop is not closed / not orderable");
            }

            var next = remaining[index];
            remaining.RemoveAt(index);
            if (next.GetEndPoint(0).DistanceTo(end) >= PointTolerance)
            {
                next = next.CreateReversed();
            }

            loop.Append(next);
            end = next.GetEndPoint(1);
        }

        return loop;
    }

    private static SlabShapeVertex? Vertex(SlabShapeEditor editor, double x, double y)
    {
        foreach (SlabShapeVertex vertex in editor.SlabShapeVertices)
        {
            var p = vertex.Position;
            if (Math.Abs(p.X - x) < XyTolerance && Math.Abs(p.Y - y) < XyTolerance)
            {
                return vertex;
            }
        }

        return null;
    }
}
