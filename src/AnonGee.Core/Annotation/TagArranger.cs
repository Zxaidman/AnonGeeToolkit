using AnonGee.Core.Geometry2D;
using AnonGee.Core.Geometry3D;

namespace AnonGee.Core.Annotation;

/// <summary>How Tag and Annotate arranges a set of existing tags.</summary>
public enum ArrangeMode
{
    /// <summary>Left edges line up with the leftmost tag.</summary>
    AlignLeft,

    /// <summary>Centres line up on the mean centre, vertically.</summary>
    AlignCenter,

    /// <summary>Right edges line up with the rightmost tag.</summary>
    AlignRight,

    /// <summary>Top edges line up with the topmost tag.</summary>
    AlignTop,

    /// <summary>Middles line up on the mean middle, horizontally.</summary>
    AlignMiddle,

    /// <summary>Bottom edges line up with the lowest tag.</summary>
    AlignBottom,

    /// <summary>Equal gaps left to right; the outermost tags stay.</summary>
    DistributeHorizontally,

    /// <summary>Equal gaps top to bottom; the outermost tags stay.</summary>
    DistributeVertically,

    /// <summary>One column, left-aligned, top tag stays, fixed gap, kept in top-to-bottom order.</summary>
    StackColumn,

    /// <summary>One row, top-aligned, left tag stays, fixed gap, kept in left-to-right order.</summary>
    StackRow,
}

/// <summary>A tag as the arranger sees it.</summary>
/// <param name="Id">The tag's element id.</param>
/// <param name="Bounds">Its rectangle in view coordinates.</param>
public sealed record TagFootprint(long Id, ViewRectangle Bounds);

/// <summary>A move the arranger wants: shift the tag head by <paramref name="Delta"/> (view coordinates).</summary>
/// <param name="Id">The tag's element id.</param>
/// <param name="Delta">The shift along U (right) and V (up).</param>
public sealed record TagMove(long Id, Point2 Delta);

/// <summary>
/// Pure tag alignment and spacing. Works on rectangles in the view plane, so it doesn't care
/// whether the tags are in a plan, a section or an elevation.
/// </summary>
/// <remarks>
/// Tags are moved by their head; the rectangle moves with it, so a delta on the rectangle is
/// the delta on the head. Only tags that actually move are returned.
/// </remarks>
public static class TagArranger
{
    /// <summary>Moves smaller than this (feet, about 0.03 mm) are dropped.</summary>
    public const double Tolerance = 1e-4;

    /// <summary>Works out the moves for <paramref name="mode"/>.</summary>
    /// <param name="tags">The tags; fewer than 2 gives no moves.</param>
    /// <param name="mode">What to do.</param>
    /// <param name="gap">Gap between stacked tags, in view units; used by the Stack modes only. Not negative.</param>
    public static IReadOnlyList<TagMove> Plan(IReadOnlyList<TagFootprint> tags, ArrangeMode mode, double gap = 0.0)
    {
        ArgumentNullException.ThrowIfNull(tags);
        ArgumentOutOfRangeException.ThrowIfNegative(gap);
        if (tags.Count < 2)
        {
            return [];
        }

        var moves = mode switch
        {
            ArrangeMode.AlignLeft => AlignU(tags, tags.Min(t => t.Bounds.MinU), t => t.Bounds.MinU),
            ArrangeMode.AlignRight => AlignU(tags, tags.Max(t => t.Bounds.MaxU), t => t.Bounds.MaxU),
            ArrangeMode.AlignCenter => AlignU(tags, tags.Average(t => t.Bounds.Center.U), t => t.Bounds.Center.U),
            ArrangeMode.AlignTop => AlignV(tags, tags.Max(t => t.Bounds.MaxV), t => t.Bounds.MaxV),
            ArrangeMode.AlignBottom => AlignV(tags, tags.Min(t => t.Bounds.MinV), t => t.Bounds.MinV),
            ArrangeMode.AlignMiddle => AlignV(tags, tags.Average(t => t.Bounds.Center.V), t => t.Bounds.Center.V),
            ArrangeMode.DistributeHorizontally => DistributeU(tags),
            ArrangeMode.DistributeVertically => DistributeV(tags),
            ArrangeMode.StackColumn => StackColumn(tags, gap),
            ArrangeMode.StackRow => StackRow(tags, gap),
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown arrange mode."),
        };

        return moves.Where(m => Math.Abs(m.Delta.X) > Tolerance || Math.Abs(m.Delta.Y) > Tolerance).ToList();
    }

    private static IEnumerable<TagMove> AlignU(IEnumerable<TagFootprint> tags, double target, Func<TagFootprint, double> edge) =>
        tags.Select(t => new TagMove(t.Id, new Point2(target - edge(t), 0)));

    private static IEnumerable<TagMove> AlignV(IEnumerable<TagFootprint> tags, double target, Func<TagFootprint, double> edge) =>
        tags.Select(t => new TagMove(t.Id, new Point2(0, target - edge(t))));

    /// <summary>Equal gaps between neighbours; when the tags overlap in total, equal centre spacing instead.</summary>
    private static IEnumerable<TagMove> DistributeU(IReadOnlyList<TagFootprint> tags)
    {
        var ordered = tags.OrderBy(t => t.Bounds.Center.U).ThenBy(t => t.Id).ToList();
        var first = ordered[0].Bounds;
        var last = ordered[^1].Bounds;
        var span = last.MaxU - first.MinU;
        var widths = ordered.Sum(t => t.Bounds.Width);
        var gap = (span - widths) / (ordered.Count - 1);
        if (gap < 0)
        {
            var step = (last.Center.U - first.Center.U) / (ordered.Count - 1);
            return ordered.Select((t, i) => new TagMove(t.Id, new Point2(first.Center.U + (step * i) - t.Bounds.Center.U, 0)));
        }

        var moves = new List<TagMove>(ordered.Count);
        var cursor = first.MinU;
        foreach (var t in ordered)
        {
            moves.Add(new TagMove(t.Id, new Point2(cursor - t.Bounds.MinU, 0)));
            cursor += t.Bounds.Width + gap;
        }

        return moves;
    }

    private static IEnumerable<TagMove> DistributeV(IReadOnlyList<TagFootprint> tags)
    {
        // Top to bottom: the top tag stays, the bottom tag stays.
        var ordered = tags.OrderByDescending(t => t.Bounds.Center.V).ThenBy(t => t.Id).ToList();
        var top = ordered[0].Bounds;
        var bottom = ordered[^1].Bounds;
        var span = top.MaxV - bottom.MinV;
        var heights = ordered.Sum(t => t.Bounds.Height);
        var gap = (span - heights) / (ordered.Count - 1);
        if (gap < 0)
        {
            var step = (top.Center.V - bottom.Center.V) / (ordered.Count - 1);
            return ordered.Select((t, i) => new TagMove(t.Id, new Point2(0, top.Center.V - (step * i) - t.Bounds.Center.V)));
        }

        var moves = new List<TagMove>(ordered.Count);
        var cursor = top.MaxV;
        foreach (var t in ordered)
        {
            moves.Add(new TagMove(t.Id, new Point2(0, cursor - t.Bounds.MaxV)));
            cursor -= t.Bounds.Height + gap;
        }

        return moves;
    }

    private static List<TagMove> StackColumn(IReadOnlyList<TagFootprint> tags, double gap)
    {
        var ordered = tags.OrderByDescending(t => t.Bounds.MaxV).ThenBy(t => t.Id).ToList();
        var left = ordered.Min(t => t.Bounds.MinU);
        var cursor = ordered[0].Bounds.MaxV;
        var moves = new List<TagMove>(ordered.Count);
        foreach (var t in ordered)
        {
            moves.Add(new TagMove(t.Id, new Point2(left - t.Bounds.MinU, cursor - t.Bounds.MaxV)));
            cursor -= t.Bounds.Height + gap;
        }

        return moves;
    }

    private static List<TagMove> StackRow(IReadOnlyList<TagFootprint> tags, double gap)
    {
        var ordered = tags.OrderBy(t => t.Bounds.MinU).ThenBy(t => t.Id).ToList();
        var top = ordered.Max(t => t.Bounds.MaxV);
        var cursor = ordered[0].Bounds.MinU;
        var moves = new List<TagMove>(ordered.Count);
        foreach (var t in ordered)
        {
            moves.Add(new TagMove(t.Id, new Point2(cursor - t.Bounds.MinU, top - t.Bounds.MaxV)));
            cursor += t.Bounds.Width + gap;
        }

        return moves;
    }
}
