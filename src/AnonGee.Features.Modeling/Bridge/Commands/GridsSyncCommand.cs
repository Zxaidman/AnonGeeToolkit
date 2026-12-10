using System.Text.Json.Nodes;
using AnonGee.Core.Bridge;
using AnonGee.Core.Structural;
using AnonGee.Features.Modeling.Shared.Builders;
using AnonGee.Revit.Documents;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitException = Autodesk.Revit.Exceptions.ApplicationException;

namespace AnonGee.Features.Modeling.Bridge.Commands;

/// <summary><c>grids.sync</c>: create grids, and move existing ones onto the line the GRIDS sheet gives.</summary>
/// <remarks>
/// Ported from <c>commands/grids.py</c>. A grid's position is synced; its extent is not, so an
/// existing grid is slid perpendicular to itself and never along, and a grid whose line runs a
/// different way is reported rather than redrawn (recreating it loses whatever is dimensioned or
/// constrained to it).
/// </remarks>
internal sealed class GridsSyncCommand : IBridgeCommand
{
    /// <inheritdoc />
    public string Name => BridgeRegistry.Grids;

    /// <inheritdoc />
    public CommandAnswer Run(UIApplication app, JsonObject envelope)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(envelope);
        var summary = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["created"] = 0, ["modified"] = 0, ["matched"] = 0, ["blocked"] = 0, ["invalid"] = 0, ["written"] = 0,
        };
        if (app.ActiveUIDocument?.Document is not { } document)
        {
            return new CommandAnswer(summary, [], "no document is open");
        }

        if (document.IsReadOnly)
        {
            return new CommandAnswer(summary, [], "this model is read-only");
        }

        var workbook = BridgeWorkbook.Path(envelope);
        var sheetName = BridgeWorkbook.SheetName(envelope, Datum.SheetGrids);
        if (workbook.Length == 0)
        {
            return new CommandAnswer(summary, [], "the job names no workbook");
        }

        var read = BridgeWorkbook.Read(workbook);
        var findings = new List<BridgeFinding>(read.Findings);
        var grid = WorkbookSheets.Sheet(read.Sheets, sheetName);
        if (grid is null)
        {
            findings.Add(new BridgeFinding("Error", sheetName, null, string.Empty, $"the workbook has no {sheetName} sheet. It has: {read.Names()}"));
            return new CommandAnswer(summary, findings, "nothing to read");
        }

        var (rows, parseIssues) = Datum.ParseGrids(grid, sheetName, BridgeWorkbook.Units(envelope));
        findings.AddRange(BridgeFinding.FromIssues(parseIssues));
        var (plans, planIssues) = Datum.PlanGrids(rows, GridBuilder.Existing(document), sheetName);
        findings.AddRange(BridgeFinding.FromIssues(planIssues));
        var counts = PlanCounts.Of(plans.Select(p => p.Action));
        summary["created"] = counts.Created;
        summary["modified"] = counts.Modified;
        summary["renamed"] = counts.Renamed;
        summary["matched"] = counts.Matched;
        summary["blocked"] = counts.Blocked;
        summary["invalid"] = counts.Invalid;

        var doing = plans.Where(p => p.WillWrite).ToList();
        if (BridgeWorkbook.DryRun(envelope))
        {
            return new CommandAnswer(summary, findings, $"dry run: {doing.Count} grid(s) would be created or moved, and nothing was written. Set Write? to Yes to build.");
        }

        if (doing.Count == 0)
        {
            return new CommandAnswer(summary, findings, "every grid already agrees with the sheet");
        }

        var written = Apply(document, doing, findings);
        summary["written"] = written;
        return new CommandAnswer(summary, findings, $"{written} grid(s) written, as one undo step");
    }

    private static int Apply(Document document, IReadOnlyList<GridPlan> plans, List<BridgeFinding> findings)
    {
        var local = new List<BridgeFinding>();
        try
        {
            var written = document.ChangeAsOne("AnonGee · Bridge grids.sync", () => document.Change("Sync grids", () =>
            {
                var count = 0;
                foreach (var plan in plans)
                {
                    try
                    {
                        if (Write(document, plan, local))
                        {
                            count++;
                        }
                    }
                    catch (Exception ex) when (ex is RevitException or ArgumentException or InvalidOperationException)
                    {
                        local.Add(BridgeFinding.Of("Error", plan.Row.Row, $"'{plan.Row.Name}': {ex.Message}"));
                    }
                }

                return count;
            }));
            findings.AddRange(local);
            return written;
        }
        catch (Exception ex) when (ex is RevitException or InvalidOperationException or ArgumentException)
        {
            findings.AddRange(local);
            findings.Add(BridgeFinding.Of("Error", null, $"the run was rolled back: {ex.Message}"));
            return 0;
        }
    }

    private static bool Write(Document document, GridPlan plan, List<BridgeFinding> findings)
    {
        if (plan.Line is not { } line)
        {
            return false;
        }

        if (plan.Action == PlanAction.Create)
        {
            var (_, note) = GridBuilder.Create(document, line, plan.Row.Name);
            if (note is not null)
            {
                findings.Add(BridgeFinding.Of("Warning", plan.Row.Row, note));
            }

            return true;
        }

        if (plan.Key is not { } key || document.GetElement(new ElementId(key)) is not { } grid || plan.CurrentLine is not { } current)
        {
            findings.Add(BridgeFinding.Of("Error", plan.Row.Row, $"'{plan.Row.Name}' vanished between planning and writing"));
            return false;
        }

        GridBuilder.MoveOnto(document, grid, current, line);
        return true;
    }
}
