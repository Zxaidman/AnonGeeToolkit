using AnonGee.Core.Bridge;
using AnonGee.Core.Structural;
using AnonGee.Features.Modeling.Shared.Builders;
using Autodesk.Revit.DB;
using RevitException = Autodesk.Revit.Exceptions.ApplicationException;

namespace AnonGee.Features.Modeling.Bridge.Commands;

/// <summary><c>columns.sync</c>: place the columns COLUMN_PLACEMENT describes.</summary>
/// <remarks>
/// Ported from <c>commands/columns.py</c>. A second run must report <c>matched</c> and nothing
/// else: that is the acceptance test, not the first run, because anything can create. The match
/// is on position and storey, never on the mark, because the marking rule repeats a mark up a
/// stack and across a floor on purpose.
/// </remarks>
internal sealed class ColumnsSyncCommand : PlacementCommand
{
    /// <inheritdoc />
    public override string Name => BridgeRegistry.Columns;

    /// <inheritdoc />
    protected override string SheetDefault => Placement.SheetColumns;

    /// <inheritdoc />
    protected override string What => "column";

    /// <inheritdoc />
    protected override (IReadOnlyList<PlacementRow> Rows, IReadOnlyList<ScheduleIssue> Issues) Parse(IReadOnlyList<IReadOnlyList<string>> grid, string sheet, SheetUnit units) =>
        Placement.ParseColumns(grid, sheet, units);

    /// <inheritdoc />
    protected override IReadOnlyList<ExistingPlacement> Existing(Document document) => ColumnBuilder.Placed(document);

    /// <inheritdoc />
    protected override int Apply(Document document, IReadOnlyList<PlacementPlan> plans, PlacementContext context)
    {
        var levels = LevelBuilder.ByFoldedName(document);
        var sizes = context.Sizes(PlacementRules.ColumnTypes);
        var patterns = context.Naming();
        var labels = context.Labels(plans.Select(p => p.Row), patterns, "column_mark");
        var marks = context.Marks();
        var cache = new Dictionary<string, FamilySymbol>(StringComparer.Ordinal);
        var written = 0;
        foreach (var plan in plans)
        {
            var row = plan.Row;
            try
            {
                var size = sizes.GetValueOrDefault(ScheduleText.Fold(row.TypeMark));
                var house = PlacementContext.TypeName(patterns, "column", row.TypeMark, ("b", size?.WidthMm), ("h", size?.DepthMm));
                var (symbol, note) = SectionTypes.Ensure(document, SectionCategory.Columns, row.TypeMark, size?.WidthMm, size?.DepthMm, cache, house);
                if (symbol is null)
                {
                    context.Add("Error", row.Row, note);
                    continue;
                }

                if (note.Length > 0)
                {
                    context.Add("Info", row.Row, note);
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

                if (!levels.TryGetValue(ScheduleText.Fold(row.BaseLevel), out var baseLevel))
                {
                    context.Add("Error", row.Row, $"no level called '{row.BaseLevel}' in this model");
                    continue;
                }

                Level? top = null;
                if (row.TopLevel.Length > 0 && !levels.TryGetValue(ScheduleText.Fold(row.TopLevel), out top))
                {
                    context.Add("Warning", row.Row, $"no level called '{row.TopLevel}'; the column was placed on {row.BaseLevel} and its top was left as the family sets it");
                }

                var point = row.PointMm!.Value;
                var placed = ColumnBuilder.Create(document, point, symbol, baseLevel, top, row.BaseOffsetMm, row.TopOffsetMm);
                marks.Write(placed, row, labels.GetValueOrDefault(ScheduleText.Fold(row.TypeMark)));
                ColumnBuilder.Rotate(document, placed, point, row.RotationDegrees);
                written++;
            }
            catch (Exception ex) when (ex is RevitException or ArgumentException or InvalidOperationException)
            {
                context.Add("Error", row.Row, $"'{row.Mark}': {ex.Message}");
            }
        }

        return written;
    }
}
