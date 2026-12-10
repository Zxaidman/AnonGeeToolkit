using AnonGee.Core.Bridge;
using AnonGee.Core.Geometry2D;
using AnonGee.Core.Structural;
using AnonGee.Features.Modeling.Shared.Builders;
using Autodesk.Revit.DB;
using RevitException = Autodesk.Revit.Exceptions.ApplicationException;

namespace AnonGee.Features.Modeling.Bridge.Commands;

/// <summary><c>footings.sync</c>: place the pads FOOTING_PLACEMENT describes, as structural foundation floors.</summary>
/// <remarks>
/// Ported from <c>commands/footings.py</c>. A pad's outline is its geometry, so a pad already
/// there under another type is reported rather than retyped. A row's outline comes from its
/// Outline cell ('x,y; x,y; x,y' about the point) or, failing that, from FOOTING_TYPES' Length
/// and Width as a rectangle.
/// </remarks>
internal sealed class FootingsSyncCommand : PlacementCommand
{
    /// <inheritdoc />
    public override string Name => BridgeRegistry.Footings;

    /// <inheritdoc />
    protected override string SheetDefault => Placement.SheetFootings;

    /// <inheritdoc />
    protected override string What => "footing";

    /// <inheritdoc />
    protected override bool MatchOnBaseLevel => false;

    /// <inheritdoc />
    protected override (IReadOnlyList<PlacementRow> Rows, IReadOnlyList<ScheduleIssue> Issues) Parse(IReadOnlyList<IReadOnlyList<string>> grid, string sheet, SheetUnit units) =>
        Placement.ParseFootings(grid, sheet, units);

    /// <inheritdoc />
    protected override IReadOnlyList<ExistingPlacement> Existing(Document document) =>
        FloorBuilder.Placed(document, BuiltInCategory.OST_StructuralFoundation);

    /// <inheritdoc />
    protected override int Apply(Document document, IReadOnlyList<PlacementPlan> plans, PlacementContext context)
    {
        var levels = LevelBuilder.ByFoldedName(document);
        var sizes = context.Sizes(PlacementRules.FootingTypes, $"this workbook has no {PlacementRules.FootingTypes} sheet, so a row with no Outline has nothing to say how big its pad is")
            .Where(p => p.Value.LengthMm is not (null or 0) && p.Value.WidthMm is not (null or 0))
            .ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        var patterns = context.Naming();
        var labels = context.Labels(plans.Select(p => p.Row), patterns, "footing_mark");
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
                    context.Add("Info", row.Row, $"'{row.Mark}' is already there as {plan.Reason}; changing a pad's type is not done automatically, because its outline is its geometry");
                    continue;
                }

                if (!levels.TryGetValue(ScheduleText.Fold(row.Level), out var level))
                {
                    context.Add("Error", row.Row, $"no level called '{row.Level}' in this model");
                    continue;
                }

                var size = sizes.GetValueOrDefault(ScheduleText.Fold(row.TypeMark));
                var house = PlacementContext.TypeName(patterns, "footing", row.TypeMark, ("l", size?.LengthMm), ("w", size?.WidthMm), ("t", size?.ThicknessMm));
                var (floorType, note) = FootingBuilder.EnsureNamedType(document, row.TypeMark, size?.ThicknessMm, cache, house);
                if (floorType is null)
                {
                    context.Add("Error", row.Row, note);
                    continue;
                }

                if (note.Length > 0)
                {
                    context.Add("Info", row.Row, note);
                }

                if (Outline(row, size, context) is not { } points)
                {
                    continue;
                }

                var (floor, skipped) = FootingBuilder.Create(
                    document, points, floorType.Id, level.Id, row.PointMm!.Value, row.RotationDegrees ?? 0.0, row.TopOffsetMm ?? 0.0, row.UniqueMark);
                marks.Write(floor, row, labels.GetValueOrDefault(ScheduleText.Fold(row.TypeMark)));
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

    private static IReadOnlyList<Point2>? Outline(PlacementRow row, TypeSizes? size, PlacementContext context)
    {
        if (row.Outline.Length > 0)
        {
            var points = PlacementRules.ParseOutline(row.Outline);
            if (points is null)
            {
                context.Add("Error", row.Row, $"'{row.Mark}' has an outline this cannot read. Corners are 'x,y; x,y; x,y', in the workbook's unit.");
            }

            return points;
        }

        if (size is null)
        {
            context.Add("Error", row.Row, $"'{row.Mark}' has no outline, and {PlacementRules.FootingTypes} does not give '{row.TypeMark}' a Length and a Width");
            return null;
        }

        return PlacementRules.PadRectangle(size.LengthMm!.Value, size.WidthMm!.Value);
    }
}
