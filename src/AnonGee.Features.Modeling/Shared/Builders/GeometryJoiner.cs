using AnonGee.Core.Diagnostics;
using Autodesk.Revit.DB;
using RevitException = Autodesk.Revit.Exceptions.ApplicationException;

namespace AnonGee.Features.Modeling.Shared.Builders;

/// <summary>
/// Joins structural elements whose boxes touch, so the stronger one cuts the weaker: column
/// over beam over slab.
/// </summary>
/// <remarks>
/// Ported from the "Join Geometry" transaction of BIM Generation / FramewinToBIM. Run it in a
/// transaction of its own after the elements are committed, so their geometry is resolved
/// before <see cref="JoinGeometryUtils"/> sees it (the fix for column-slab and column-beam
/// joins that failed). A loose box test occasionally joins a pair that only touches, which
/// makes Revit warn "joined but do not intersect"; the caller's transaction should swallow
/// warnings (<c>ChangeQuietly</c>).
/// </remarks>
public static class GeometryJoiner
{
    /// <summary>Box tolerance, feet (about 24 mm), as the Python used.</summary>
    public const double ToleranceFeet = 0.08;

    /// <summary>
    /// Joins every <paramref name="dominant"/> to every overlapping <paramref name="subordinate"/>
    /// and makes the dominant one cut. <paramref name="tolerance"/> (feet) widens the box test, or
    /// narrows it when negative. Returns (joined, failed). Requires a transaction.
    /// </summary>
    public static (int Joined, int Failed) JoinOrdered(Document document, IReadOnlyList<Element> dominant, IReadOnlyList<Element> subordinate, double tolerance = ToleranceFeet)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(dominant);
        ArgumentNullException.ThrowIfNull(subordinate);
        var joined = 0;
        var failed = 0;
        var boxes = subordinate.Select(e => (Element: e, Box: e.get_BoundingBox(null))).ToList();
        foreach (var first in dominant)
        {
            var box = first.get_BoundingBox(null);
            foreach (var (second, other) in boxes)
            {
                if (first.Id == second.Id || !Overlaps(box, other, tolerance))
                {
                    continue;
                }

                try
                {
                    if (!JoinGeometryUtils.AreElementsJoined(document, first, second))
                    {
                        JoinGeometryUtils.JoinGeometry(document, first, second);
                        joined++;
                    }

                    if (!JoinGeometryUtils.IsCuttingElementInJoin(document, first, second))
                    {
                        JoinGeometryUtils.SwitchJoinOrder(document, first, second);
                    }
                }
                catch (Exception ex) when (ex is RevitException or ArgumentException or InvalidOperationException)
                {
                    FileLog.Info($"Join {first.Id.Value} > {second.Id.Value} refused: {ex.Message}");
                    failed++;
                }
            }
        }

        return (joined, failed);
    }

    /// <summary>True when the two boxes overlap within <paramref name="tolerance"/> (feet). False when either is missing.</summary>
    public static bool Overlaps(BoundingBoxXYZ? first, BoundingBoxXYZ? second, double tolerance = ToleranceFeet)
    {
        if (first is null || second is null)
        {
            return false;
        }

        return !(first.Max.X + tolerance < second.Min.X || first.Min.X - tolerance > second.Max.X
            || first.Max.Y + tolerance < second.Min.Y || first.Min.Y - tolerance > second.Max.Y
            || first.Max.Z + tolerance < second.Min.Z || first.Min.Z - tolerance > second.Max.Z);
    }
}
