using AnonGee.Core.Geometry2D;

namespace AnonGee.Core.Sheets;

/// <summary>Which point of a viewport is made to match across sheets.</summary>
public enum ViewportAnchor
{
    /// <summary>The model's origin: plans of the same scale then show grids at the same place on every sheet.</summary>
    ModelOrigin,

    /// <summary>The centre of the viewport box.</summary>
    Centre,

    /// <summary>The top-left corner of the viewport box.</summary>
    TopLeft,

    /// <summary>The bottom-left corner of the viewport box.</summary>
    BottomLeft,
}

/// <summary>A viewport on a sheet, as plain data.</summary>
/// <param name="Id">Viewport (or schedule instance) id.</param>
/// <param name="SheetId">The sheet it is on.</param>
/// <param name="ViewName">Name of the view it shows.</param>
/// <param name="ViewType">Revit's view type ("FloorPlan", "Section"); only like types are aligned.</param>
/// <param name="Scale">View scale (100 for 1:100).</param>
/// <param name="Box">Its box on the sheet.</param>
/// <param name="ModelOrigin">Where the model origin falls on the sheet, when the view can say.</param>
public sealed record ViewportInfo(long Id, long SheetId, string ViewName, string ViewType, int Scale, Rect2 Box, Point2? ModelOrigin)
{
    /// <summary>"Level 1 (1:100)" for lists.</summary>
    public string Label => $"{ViewName} (1:{Scale})";
}

/// <summary>A sheet and its viewports, for the alignment tab.</summary>
/// <param name="Id">Sheet id.</param>
/// <param name="Number">Sheet number.</param>
/// <param name="Name">Sheet name.</param>
/// <param name="Viewports">Its viewports (schedules and legends left out: they do not align by model).</param>
public sealed record SheetViewports(long Id, string Number, string Name, IReadOnlyList<ViewportInfo> Viewports)
{
    /// <summary>"A101 - Ground Floor".</summary>
    public string Label => $"{Number} - {Name}";
}

/// <summary>One viewport to move.</summary>
/// <param name="Target">The viewport.</param>
/// <param name="Offset">How far to move it on the sheet.</param>
public sealed record ViewportMove(ViewportInfo Target, Point2 Offset);

/// <summary>
/// Lines viewports on many sheets up with a reference viewport. Pure: the Revit side supplies
/// boxes and model-origin points and applies the offsets.
/// </summary>
public static class ViewportAlignment
{
    /// <summary>Offsets smaller than this (about 0.03 mm in feet) count as aligned.</summary>
    public const double Tolerance = 1e-4;

    /// <summary>The anchor point of <paramref name="viewport"/>, or null when it has none (no model origin).</summary>
    public static Point2? AnchorOf(ViewportInfo viewport, ViewportAnchor anchor)
    {
        ArgumentNullException.ThrowIfNull(viewport);
        return anchor switch
        {
            ViewportAnchor.ModelOrigin => viewport.ModelOrigin,
            ViewportAnchor.Centre => viewport.Box.Centre,
            ViewportAnchor.TopLeft => viewport.Box.TopLeft,
            ViewportAnchor.BottomLeft => viewport.Box.BottomLeft,
            _ => throw new ArgumentOutOfRangeException(nameof(anchor), anchor, null),
        };
    }

    /// <summary>
    /// The viewport on a sheet that matches <paramref name="reference"/>: same view type, then same
    /// scale, then the largest box. Null when the sheet has no viewport of that type.
    /// </summary>
    public static ViewportInfo? Match(ViewportInfo reference, IEnumerable<ViewportInfo> candidates)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(candidates);
        return candidates
            .Where(c => c.Id != reference.Id && string.Equals(c.ViewType, reference.ViewType, StringComparison.Ordinal))
            .OrderByDescending(c => c.Scale == reference.Scale)
            .ThenByDescending(c => c.Box.Area)
            .FirstOrDefault();
    }

    /// <summary>
    /// The moves that bring each target's anchor onto the reference's. Targets already in place
    /// are left out; targets with no anchor are returned in <paramref name="skipped"/>.
    /// </summary>
    public static IReadOnlyList<ViewportMove> Plan(
        ViewportInfo reference,
        IEnumerable<ViewportInfo> targets,
        ViewportAnchor anchor,
        out IReadOnlyList<ViewportInfo> skipped)
    {
        ArgumentNullException.ThrowIfNull(targets);
        var goal = AnchorOf(reference, anchor)
            ?? throw new InvalidOperationException($"{reference.ViewName} cannot be aligned by model origin. Choose a box corner or centre instead.");

        var moves = new List<ViewportMove>();
        var noAnchor = new List<ViewportInfo>();
        foreach (var target in targets)
        {
            if (AnchorOf(target, anchor) is not Point2 from)
            {
                noAnchor.Add(target);
                continue;
            }

            var offset = goal - from;
            if (offset.Length > Tolerance)
            {
                moves.Add(new ViewportMove(target, offset));
            }
        }

        skipped = noAnchor;
        return moves;
    }
}
