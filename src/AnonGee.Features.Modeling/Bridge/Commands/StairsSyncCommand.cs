using System.Globalization;
using AnonGee.Core.Bridge;
using AnonGee.Core.Structural;
using AnonGee.Core.Units;
using AnonGee.Features.Modeling.Shared.Builders;
using AnonGee.Revit.Documents;
using Autodesk.Revit.DB;
using RevitException = Autodesk.Revit.Exceptions.ApplicationException;

namespace AnonGee.Features.Modeling.Bridge.Commands;

/// <summary><c>stairs.sync</c>: build the flights STAIR_PLACEMENT describes, as real Revit stairs.</summary>
/// <remarks>
/// <para>Ported from <c>commands/stairs.py</c> (0.2.0). A flight leaves its Level at the From
/// intersection and climbs toward the To intersection to its TopLevel; STAIR_TYPES gives the
/// width, waist, tread and nominal riser, and <see cref="Flight.Solve"/> works out the risers
/// exactly as Revit will.</para>
/// <para><b>The one command that cannot be all-or-nothing.</b> <c>StairsEditScope</c> refuses to
/// start while a transaction is open, so each flight commits its own scope inside the group.
/// The group keeps the single undo step; a run that fails on the fourth of five flights leaves
/// three built, and the finding says so rather than hiding it.</para>
/// </remarks>
internal sealed class StairsSyncCommand : PlacementCommand
{
    /// <inheritdoc />
    public override string Name => BridgeRegistry.Stairs;

    /// <inheritdoc />
    protected override string SheetDefault => Placement.SheetStairs;

    /// <inheritdoc />
    protected override string What => "stair flight";

    /// <inheritdoc />
    protected override bool BetweenIntersections => true;

    /// <inheritdoc />
    protected override bool OwnsTransactions => true;

    /// <inheritdoc />
    protected override (IReadOnlyList<PlacementRow> Rows, IReadOnlyList<ScheduleIssue> Issues) Parse(IReadOnlyList<IReadOnlyList<string>> grid, string sheet, SheetUnit units) =>
        Flatten(Placement.ParseStairs(grid, sheet, units));

    /// <inheritdoc />
    protected override IReadOnlyList<ExistingPlacement> Existing(Document document) => StairBuilder.Placed(document);

    /// <inheritdoc />
    protected override int Apply(Document document, IReadOnlyList<PlacementPlan> plans, PlacementContext context)
    {
        var levels = LevelBuilder.ByFoldedName(document);
        var sizes = StairSizes(context);
        var patterns = context.Naming();
        var marks = context.Marks();
        var byMark = new Dictionary<string, ElementId>(StringComparer.Ordinal);
        var cache = new Dictionary<string, ElementId>(StringComparer.Ordinal);
        var written = 0;
        foreach (var plan in plans)
        {
            var row = plan.Row;
            try
            {
                var size = sizes.GetValueOrDefault(ScheduleText.Fold(row.TypeMark)) ?? new StairTypeSizes(null, null, null, null);
                levels.TryGetValue(ScheduleText.Fold(row.Level), out var baseLevel);
                levels.TryGetValue(ScheduleText.Fold(row.TopLevel), out var top);
                if (baseLevel is null || top is null)
                {
                    context.Add("Error", row.Row, $"no level called '{(baseLevel is null ? row.Level : row.TopLevel)}' in this model - a flight needs both the level it leaves and the one it arrives at");
                    continue;
                }

                var rise = Length.FeetToMm(top.Elevation - baseLevel.Elevation);
                var (flight, issues) = Flight.Solve(rise, size, context.Sheet, row.Row, row.Mark, PlacementRules.Distance(row.StartMm, row.EndMm));
                foreach (var issue in issues)
                {
                    context.Add(issue.SeverityText, row.Row, issue.Message);
                }

                if (flight is null)
                {
                    continue;
                }

                var (typeId, note) = EnsureType(document, row, size, flight, patterns, byMark, cache);
                if (typeId is null)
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
                    written += Retype(document, plan, row, typeId, context);
                    continue;
                }

                if (PlacementRules.Direction(row.StartMm, row.EndMm) is not { } direction)
                {
                    context.Add("Error", row.Row, $"'{row.Mark}' starts and ends at the same place, so it has no direction to climb in");
                    continue;
                }

                var built = StairBuilder.Create(document, row.StartMm!.Value, direction, baseLevel, top, flight, typeId, row.UniqueMark);
                WriteMark(document, built, row, marks);
                context.Add("Info", row.Row, Quantities(flight, row));
                written++;
            }
            catch (Exception ex) when (ex is RevitException or ArgumentException or InvalidOperationException)
            {
                context.Add("Error", row.Row, $"'{row.Mark}': {ex.Message}. Flights already built in this run stay built - a stair commits its own scope, so this one cannot be rolled back with the others.");
            }
        }

        return written;
    }

    /// <summary>The flight's numbers, as the Python reported them.</summary>
    internal static string Quantities(Flight flight, PlacementRow row) => string.Format(
        CultureInfo.InvariantCulture,
        "{0}: {1} risers of {2:0.0} mm, {3} treads of {4:0} mm, run {5:0} mm, pitch {6:0.0} deg, waist {7:0} mm",
        row.Mark, flight.Risers, flight.RiserMm, flight.Treads, flight.TreadMm, flight.RunMm, flight.PitchDegrees, flight.WaistMm);

    private static (ElementId? TypeId, string Note) EnsureType(
        Document document, PlacementRow row, StairTypeSizes size, Flight flight, IReadOnlyDictionary<string, string> patterns,
        Dictionary<string, ElementId> byMark, Dictionary<string, ElementId> cache)
    {
        var key = ScheduleText.Fold(row.TypeMark);
        if (byMark.TryGetValue(key, out var known))
        {
            return (known, string.Empty);
        }

        try
        {
            var house = PlacementContext.TypeName(patterns, "stair", row.TypeMark, ("w", flight.WidthMm), ("t", flight.WaistMm));
            var (typeId, note) = document.Change("AnonGee stair type", () => StairBuilder.EnsureType(document, row.TypeMark, size, cache, house));
            if (typeId is not null)
            {
                byMark[key] = typeId;
            }

            return (typeId, note);
        }
        catch (Exception ex) when (ex is RevitException or ArgumentException or InvalidOperationException)
        {
            return (null, $"could not prepare a stair type: {ex.Message}");
        }
    }

    private static int Retype(Document document, PlacementPlan plan, PlacementRow row, ElementId typeId, PlacementContext context)
    {
        if (plan.Existing is not { } id || document.GetElement(new ElementId(id)) is not { } instance)
        {
            context.Add("Error", row.Row, $"'{row.Mark}' vanished between planning and writing");
            return 0;
        }

        bool took;
        try
        {
            took = document.Change("AnonGee stair retype", () => StairBuilder.SetType(instance, typeId));
        }
        catch (Exception ex) when (ex is RevitException or InvalidOperationException)
        {
            context.Add("Error", row.Row, $"'{row.Mark}': {ex.Message}");
            return 0;
        }

        if (!took)
        {
            context.Add("Warning", row.Row, $"'{row.Mark}' is there but Revit would not change its type to {row.TypeMark}");
            return 0;
        }

        return 1;
    }

    private static void WriteMark(Document document, Element built, PlacementRow row, MarkWriter marks)
    {
        try
        {
            document.Change("AnonGee stair mark", () => marks.Write(built, row));
        }
        catch (Exception ex) when (ex is RevitException or InvalidOperationException)
        {
            // The flight is built and carries its Mark from the edit scope; only the label is lost.
            AnonGee.Core.Diagnostics.FileLog.Info($"Bridge stairs.sync: mark on '{row.Mark}' not written: {ex.Message}");
        }
    }

    private static IReadOnlyDictionary<string, StairTypeSizes> StairSizes(PlacementContext context)
    {
        if (context.SheetOf(PlacementRules.StairTypes) is not { } grid)
        {
            context.Add("Warning", null, $"this workbook has no {PlacementRules.StairTypes} sheet, so no flight can be sized");
            return new Dictionary<string, StairTypeSizes>(StringComparer.Ordinal);
        }

        var (found, issues) = Placement.ParseStairTypes(grid, PlacementRules.StairTypes, context.Units);
        context.Findings.AddRange(BridgeFinding.FromIssues(issues));
        return found;
    }
}
