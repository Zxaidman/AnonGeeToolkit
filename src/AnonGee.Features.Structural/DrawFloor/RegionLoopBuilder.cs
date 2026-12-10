using AnonGee.Core.Diagnostics;
using AnonGee.Core.Geometry2D;
using Autodesk.Revit.DB;

namespace AnonGee.Features.Structural.DrawFloor;

/// <summary>A region boundary as a Revit curve loop.</summary>
/// <param name="Loop">The closed loop.</param>
/// <param name="CurveCount">Curves in the loop.</param>
/// <param name="ArcCount">Of which arcs.</param>
internal sealed record RegionLoop(CurveLoop Loop, int CurveCount, int ArcCount);

/// <summary>Turns a region's boundary runs into a <see cref="CurveLoop"/>, rebuilding arcs.</summary>
/// <remarks>
/// Ported from Draw Floor 1.4.1 <c>build_loop</c> (1.3.0: arcs survive as real arcs instead of
/// 48 chords per circle). An arc that Revit refuses falls back to its chords.
/// </remarks>
internal static class RegionLoopBuilder
{
    /// <summary>The loop at <paramref name="elevation"/>, or null when fewer than three curves survive or they do not join.</summary>
    public static RegionLoop? Build(IReadOnlyList<BoundaryRun> runs, double elevation, double shortCurve)
    {
        var curves = new List<Curve>();
        var arcs = 0;
        foreach (var run in runs)
        {
            if (run.ArcThrough(shortCurve) is { } through)
            {
                try
                {
                    curves.Add(Arc.Create(At(through.Start, elevation), At(through.End, elevation), At(through.Middle, elevation)));
                    arcs++;
                    continue;
                }
                catch (Autodesk.Revit.Exceptions.ApplicationException ex)
                {
                    FileLog.Info($"Draw Floor: arc rebuild failed, using chords: {ex.Message}");
                }
            }

            for (var i = 0; i < run.Simplified.Count - 1; i++)
            {
                var a = At(run.Simplified[i], elevation);
                var b = At(run.Simplified[i + 1], elevation);
                if (a.DistanceTo(b) > shortCurve)
                {
                    curves.Add(Line.CreateBound(a, b));
                }
            }
        }

        if (curves.Count < 3)
        {
            return null;
        }

        var loop = new CurveLoop();
        try
        {
            foreach (var curve in curves)
            {
                loop.Append(curve);
            }
        }
        catch (Autodesk.Revit.Exceptions.ArgumentException ex)
        {
            FileLog.Info($"Draw Floor: boundary curves do not join: {ex.Message}");
            loop.Dispose();
            return null;
        }

        return new RegionLoop(loop, curves.Count, arcs);
    }

    private static XYZ At(Point2 point, double elevation) => new(point.X, point.Y, elevation);
}
