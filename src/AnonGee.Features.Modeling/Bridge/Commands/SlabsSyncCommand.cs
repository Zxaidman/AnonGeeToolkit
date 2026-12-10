using AnonGee.Core.Bridge;
using AnonGee.Core.Geometry2D;
using AnonGee.Core.Structural;
using AnonGee.Features.Modeling.Shared.Builders;
using Autodesk.Revit.DB;
using RevitException = Autodesk.Revit.Exceptions.ApplicationException;

namespace AnonGee.Features.Modeling.Bridge.Commands;

/// <summary><c>slabs.sync</c>: place the slab panels SLAB_PLACEMENT describes, as floors.</summary>
/// <remarks>
/// Ported from <c>commands/slabs.py</c>. A panel spans four grids, and each edge is inset by half
/// the width of the beam actually on that edge (from BEAM_PLACEMENT and BEAM_TYPES) under the
/// default EdgeRule, inner face of beam. Outer face pushes the edge out; grid line leaves it.
/// </remarks>
internal sealed class SlabsSyncCommand : PlacementCommand
{
    /// <inheritdoc />
    public override string Name => BridgeRegistry.Slabs;

    /// <inheritdoc />
    protected override string SheetDefault => Placement.SheetSlabs;

    /// <inheritdoc />
    protected override string What => "slab";

    /// <inheritdoc />
    protected override bool BetweenIntersections => true;

    /// <inheritdoc />
    protected override (IReadOnlyList<PlacementRow> Rows, IReadOnlyList<ScheduleIssue> Issues) Parse(IReadOnlyList<IReadOnlyList<string>> grid, string sheet, SheetUnit units) =>
        Placement.ParseSlabs(grid, sheet, units);

    /// <inheritdoc />
    protected override IReadOnlyList<ExistingPlacement> Existing(Document document) =>
        FloorBuilder.Placed(document, BuiltInCategory.OST_Floors);

    /// <inheritdoc />
    protected override int Apply(Document document, IReadOnlyList<PlacementPlan> plans, PlacementContext context)
    {
        var levels = LevelBuilder.ByFoldedName(document);
        var sizes = context.Sizes(PlacementRules.SlabTypes);
        var widths = BeamWidths(context);
        var patterns = context.Naming();
        var marks = context.Marks();
        var cache = new Dictionary<string, FloorType>(StringComparer.Ordinal);
        var written = 0;
        foreach (var plan in plans)
        {
            var row = plan.Row;
            try
            {
                if (plan.Action == PlanAction.Modify)
                {
                    context.Add("Info", row.Row, $"'{row.Mark}' is already there as {plan.Reason}; a slab's outline is its geometry, so its type is not changed automatically");
                    continue;
                }

                if (!levels.TryGetValue(ScheduleText.Fold(row.Level), out var level))
                {
                    context.Add("Error", row.Row, $"no level called '{row.Level}' in this model");
                    continue;
                }

                var size = sizes.GetValueOrDefault(ScheduleText.Fold(row.TypeMark));
                var house = PlacementContext.TypeName(patterns, "slab", row.TypeMark, ("t", size?.ThicknessMm));
                var (floorType, note) = FootingBuilder.EnsureNamedType(document, row.TypeMark, size?.ThicknessMm, cache, house);
                if (floorType is null)
                {
                    context.Add("Error", row.Row, note);
                    continue;
                }

                if (note.Length > 0)
                {
                    context.AddOnce(note, "Info", row.Row, note);
                }

                if (row.StartMm is null || row.EndMm is null)
                {
                    continue;
                }

                var corners = PlacementRules.SlabPanel(row, widths, out var missing);
                if (missing.Count > 0)
                {
                    context.AddOnce("no-beam", "Info", row.Row, PlacementRules.NoBeamNote(row, missing));
                }

                if (corners is null)
                {
                    context.Add("Error", row.Row, $"'{row.Mark}' is smaller than the beams around it once inset, so there is no slab left to draw");
                    continue;
                }

                var (floor, skipped) = FootingBuilder.Create(document, corners, floorType.Id, level.Id, default(Point2), 0.0, row.OffsetMm ?? 0.0, row.UniqueMark);
                marks.Write(floor, row);
                if (skipped > 0)
                {
                    context.Add("Warning", row.Row, $"{skipped} edge(s) of '{row.Mark}' were too short to draw");
                }

                written++;
            }
            catch (Exception ex) when (ex is RevitException or ArgumentException or InvalidOperationException)
            {
                context.Add("Error", row.Row, $"'{row.Mark}': {ex.Message}");
            }
        }

        return written;
    }

    /// <summary>Every beam's width from BEAM_PLACEMENT and BEAM_TYPES. Warns, and gives none, when there is no BEAM_PLACEMENT.</summary>
    private static IReadOnlyDictionary<string, double> BeamWidths(PlacementContext context)
    {
        if (context.SheetOf(Placement.SheetBeams) is not { } grid)
        {
            context.Add("Warning", null, $"this workbook has no {Placement.SheetBeams} sheet, so slab edges cannot be inset to the beams and are left on the grid lines");
            return new Dictionary<string, double>(StringComparer.Ordinal);
        }

        var (sections, _) = Placement.ParseTypes(context.SheetOf(PlacementRules.BeamTypes) ?? [], PlacementRules.BeamTypes, context.Units);
        var (groups, _) = Placement.ParseBeams(grid, Placement.SheetBeams, context.Units);
        return PlacementRules.BeamWidths(groups.SelectMany(g => g), sections);
    }
}
