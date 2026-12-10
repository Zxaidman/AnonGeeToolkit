using AnonGee.Core.Diagnostics;
using AnonGee.Core.Structural;
using AnonGee.Core.Units;
using Autodesk.Revit.DB;
using RevitException = Autodesk.Revit.Exceptions.ApplicationException;
using Segment2 = AnonGee.Core.Structural.Segment2;

namespace AnonGee.Features.Modeling.Shared.Builders;

/// <summary>
/// Creates and moves straight grids. Nothing here opens a transaction.
/// </summary>
/// <remarks>
/// Ported from <c>commands/grids.py</c>. A grid is moved, never redrawn: the planner has already
/// refused one whose direction differs, so a translation is the whole difference, and moving
/// keeps every dimension and constraint attached to it. An arc grid has no straight line to
/// compare and is invisible to <see cref="Existing"/>, so a sheet naming it gets a clear refusal
/// from Revit on the duplicate name rather than a silent match.
/// </remarks>
public static class GridBuilder
{
    /// <summary>The model's straight grids as the datum planner sees them (mm).</summary>
    public static IReadOnlyList<ExistingGrid> Existing(Document document)
    {
        var found = new List<ExistingGrid>();
        foreach (var (name, grid) in ModelDatum.Grids(document))
        {
            if (ModelDatum.SegmentMm(grid) is { } segment)
            {
                found.Add(new ExistingGrid(name, grid.Id.Value, segment));
            }
        }

        return found;
    }

    /// <summary>Draws a grid along <paramref name="lineMm"/> and names it. Requires a transaction.</summary>
    public static (Grid Grid, string? Note) Create(Document document, Segment2 lineMm, string name)
    {
        ArgumentNullException.ThrowIfNull(document);
        var line = Line.CreateBound(ToXyz(lineMm.Start), ToXyz(lineMm.End));
        var grid = Grid.Create(document, line);
        try
        {
            grid.Name = name;
            return (grid, null);
        }
        catch (Exception ex) when (ex is RevitException or ArgumentException)
        {
            FileLog.Info($"Grid: name '{name}' refused: {ex.Message}");
            return (grid, $"created but Revit would not take the name '{name}': {ex.Message}");
        }
    }

    /// <summary>
    /// Slides a grid perpendicular to itself so it lies on <paramref name="wantedMm"/>'s line
    /// (never along it, which would drag its extents off the building). Requires a transaction.
    /// </summary>
    public static void MoveOnto(Document document, Element grid, Segment2 currentMm, Segment2 wantedMm)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(grid);
        var shift = GridGeometry.PerpendicularShift(currentMm, wantedMm);
        ElementTransformUtils.MoveElement(document, grid.Id, new XYZ(Length.MmToFeet(shift.X), Length.MmToFeet(shift.Y), 0.0));
    }

    private static XYZ ToXyz(AnonGee.Core.Geometry2D.Point2 point) => new(Length.MmToFeet(point.X), Length.MmToFeet(point.Y), 0.0);
}
