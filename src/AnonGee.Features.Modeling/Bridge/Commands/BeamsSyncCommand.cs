using AnonGee.Core.Bridge;
using AnonGee.Core.Structural;
using AnonGee.Features.Modeling.Shared.Builders;
using Autodesk.Revit.DB;
using RevitException = Autodesk.Revit.Exceptions.ApplicationException;

namespace AnonGee.Features.Modeling.Bridge.Commands;

/// <summary><c>beams.sync</c>: place the beams BEAM_PLACEMENT describes, between two grid intersections.</summary>
/// <remarks>
/// Ported from <c>commands/beams.py</c>. A beam is cut back to the face of the column under each
/// end (half the column's dimension along the beam's own direction, from COLUMN_PLACEMENT and
/// COLUMN_TYPES) unless its EdgeRule says grid line. An end with no column stays on the grid
/// and says so once.
/// </remarks>
internal sealed class BeamsSyncCommand : PlacementCommand
{
    /// <inheritdoc />
    public override string Name => BridgeRegistry.Beams;

    /// <inheritdoc />
    protected override string SheetDefault => Placement.SheetBeams;

    /// <inheritdoc />
    protected override string What => "beam";

    /// <inheritdoc />
    protected override bool BetweenIntersections => true;

    /// <inheritdoc />
    protected override (IReadOnlyList<PlacementRow> Rows, IReadOnlyList<ScheduleIssue> Issues) Parse(IReadOnlyList<IReadOnlyList<string>> grid, string sheet, SheetUnit units) =>
        Flatten(Placement.ParseBeams(grid, sheet, units));

    /// <inheritdoc />
    protected override IReadOnlyList<ExistingPlacement> Existing(Document document) => FramingBuilder.Placed(document);

    /// <inheritdoc />
    protected override int Apply(Document document, IReadOnlyList<PlacementPlan> plans, PlacementContext context)
    {
        var levels = LevelBuilder.ByFoldedName(document);
        var sizes = context.Sizes(PlacementRules.BeamTypes);
        var faces = ColumnFaces(context);
        var patterns = context.Naming();
        var labels = context.Labels(plans.Select(p => p.Row), patterns, "beam_mark");
        var marks = context.Marks();
        var cache = new Dictionary<string, FamilySymbol>(StringComparer.Ordinal);
        var written = 0;
        foreach (var plan in plans)
        {
            var row = plan.Row;
            try
            {
                var size = sizes.GetValueOrDefault(ScheduleText.Fold(row.TypeMark));
                var house = PlacementContext.TypeName(patterns, "beam", row.TypeMark, ("b", size?.WidthMm), ("h", size?.DepthMm));
                var (symbol, note) = SectionTypes.Ensure(document, SectionCategory.Framing, row.TypeMark, size?.WidthMm, size?.DepthMm, cache, house);
                if (symbol is null)
                {
                    context.Add("Error", row.Row, note);
                    continue;
                }

                if (note.Length > 0)
                {
                    context.AddOnce(note, "Info", row.Row, note);
                }

                if (plan.Action == PlanAction.Modify)
                {
                    if (plan.Existing is not { } id || document.GetElement(new ElementId(id)) is not FamilyInstance instance)
                    {
                        context.Add("Error", row.Row, $"'{row.Mark}' vanished between planning and writing");
                        continue;
                    }

                    if (ColumnBuilder.SetType(instance, symbol))
                    {
                        written++;
                    }
                    else
                    {
                        context.Add("Warning", row.Row, $"'{row.Mark}' is there but Revit would not change its type to {row.TypeMark}");
                    }

                    continue;
                }

                if (!levels.TryGetValue(ScheduleText.Fold(row.Level), out var level))
                {
                    context.Add("Error", row.Row, $"no level called '{row.Level}' in this model");
                    continue;
                }

                var cutback = PlacementRules.Cutback(row, faces, out var missing);
                if (missing.Count > 0)
                {
                    context.AddOnce("no-column", "Info", row.Row, PlacementRules.NoColumnNote(row, missing));
                }

                var (start, end) = PlacementRules.Trim(row.StartMm!.Value, row.EndMm!.Value, cutback);
                var placed = FramingBuilder.Create(document, start, end, symbol, level, row.OffsetMm ?? 0.0);
                marks.Write(placed, row, labels.GetValueOrDefault(ScheduleText.Fold(row.TypeMark)));
                written++;
            }
            catch (Exception ex) when (ex is RevitException or ArgumentException or InvalidOperationException)
            {
                context.Add("Error", row.Row, $"'{row.Mark}': {ex.Message}");
            }
        }

        return written;
    }

    /// <summary>Every column's faces from COLUMN_PLACEMENT and COLUMN_TYPES, read once. Empty when there is no such sheet.</summary>
    private static IReadOnlyDictionary<string, ColumnFace> ColumnFaces(PlacementContext context)
    {
        if (context.SheetOf(Placement.SheetColumns) is not { } grid)
        {
            return new Dictionary<string, ColumnFace>(StringComparer.Ordinal);
        }

        var (sections, _) = Placement.ParseTypes(context.SheetOf(PlacementRules.ColumnTypes) ?? [], PlacementRules.ColumnTypes, context.Units);
        var (rows, _) = Placement.ParseColumns(grid, Placement.SheetColumns, context.Units);
        return PlacementRules.ColumnFaces(rows, sections);
    }
}
