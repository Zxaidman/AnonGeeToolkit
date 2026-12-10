using System.Text.Json.Nodes;
using AnonGee.Core.Bridge;
using AnonGee.Core.Structural;
using AnonGee.Features.Modeling.Shared.Builders;
using AnonGee.Revit.Documents;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitException = Autodesk.Revit.Exceptions.ApplicationException;

namespace AnonGee.Features.Modeling.Bridge.Commands;

/// <summary><c>levels.sync</c>: create, move and rename levels to match the LEVELS sheet.</summary>
/// <remarks>
/// <para>Ported from <c>commands/levels.py</c> (0.2.0). A level is never deleted, and never
/// renamed unless the sheet names it in RenameFrom.</para>
/// <para>Elevations may be measured from the survey point, so the model's survey offset is
/// read first. When INFO gives SURVEY_OFFSET and APPLY_SURVEY_OFFSET is Yes (and this is not a
/// dry run) the survey point is moved first, in its own transaction, because it re-coordinates
/// the whole project and a spreadsheet import must not decide that on its own.</para>
/// </remarks>
internal sealed class LevelsSyncCommand : IBridgeCommand
{
    /// <inheritdoc />
    public string Name => BridgeRegistry.Levels;

    /// <inheritdoc />
    public CommandAnswer Run(UIApplication app, JsonObject envelope)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(envelope);
        var summary = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["created"] = 0, ["modified"] = 0, ["renamed"] = 0, ["matched"] = 0, ["blocked"] = 0, ["invalid"] = 0, ["written"] = 0,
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
        var sheetName = BridgeWorkbook.SheetName(envelope, Datum.SheetLevels);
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

        var units = BridgeWorkbook.Units(envelope);
        var (rows, parseIssues) = Datum.ParseLevels(grid, sheetName, units);
        findings.AddRange(BridgeFinding.FromIssues(parseIssues));

        var dryRun = BridgeWorkbook.DryRun(envelope);
        var (offsetMm, offsetNote) = SurveyOffset(document);
        if (WorkbookSheets.WantedSurveyOffsetMm(read.Sheets) is { } wanted && !dryRun && WorkbookSheets.ApplySurveyOffset(read.Sheets))
        {
            (offsetMm, offsetNote) = MoveSurvey(document, wanted, findings);
        }

        findings.AddRange(BridgeFinding.FromIssues(Datum.ResolveElevations(rows, offsetMm, sheetName)));
        var (plans, planIssues) = Datum.PlanLevels(rows, LevelBuilder.Existing(document), sheet: sheetName);
        findings.AddRange(BridgeFinding.FromIssues(planIssues));
        var counts = PlanCounts.Of(plans.Select(p => p.Action));
        summary["created"] = counts.Created;
        summary["modified"] = counts.Modified;
        summary["renamed"] = counts.Renamed;
        summary["matched"] = counts.Matched;
        summary["blocked"] = counts.Blocked;
        summary["invalid"] = counts.Invalid;

        var doing = plans.Where(p => p.WillWrite).ToList();
        var reading = $"read as {WorkbookSheets.UnitText(units)}; {offsetNote}";
        if (dryRun)
        {
            return new CommandAnswer(summary, findings, $"dry run: {doing.Count} level(s) would be created or changed, and nothing was written. Set Write? to Yes to build. ({reading})");
        }

        if (doing.Count == 0)
        {
            return new CommandAnswer(summary, findings, "every level already agrees with the sheet");
        }

        var written = Apply(document, doing, findings);
        summary["written"] = written;
        return new CommandAnswer(summary, findings, $"{written} level(s) written, as one undo step ({reading})");
    }

    private static (double? OffsetMm, string Note) SurveyOffset(Document document)
    {
        try
        {
            return ModelDatum.SurveyOffsetMm(document);
        }
        catch (RevitException ex)
        {
            return (null, $"the survey offset could not be read: {ex.Message}");
        }
    }

    private static (double? OffsetMm, string Note) MoveSurvey(Document document, double wantedMm, List<BridgeFinding> findings)
    {
        try
        {
            var (moved, note) = document.Change("AnonGee · Bridge survey point", () => ModelDatum.SetSurveyOffsetMm(document, wantedMm));
            findings.Add(new BridgeFinding(moved ? "Info" : "Warning", WorkbookSheets.InfoSheet, null, string.Empty, $"{WorkbookSheets.ApplySurveyKey} was Yes, so {note}"));
        }
        catch (Exception ex) when (ex is RevitException or InvalidOperationException or ArgumentException)
        {
            findings.Add(new BridgeFinding("Warning", WorkbookSheets.InfoSheet, null, string.Empty, $"the survey point would not move: {ex.Message}"));
        }

        return SurveyOffset(document);
    }

    /// <summary>One transaction in one group: one undo step. Rolled back whole if it throws.</summary>
    private static int Apply(Document document, IReadOnlyList<LevelPlan> plans, List<BridgeFinding> findings)
    {
        var local = new List<BridgeFinding>();
        try
        {
            var written = document.ChangeAsOne("AnonGee · Bridge levels.sync", () => document.Change("Sync levels", () =>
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

    private static bool Write(Document document, LevelPlan plan, List<BridgeFinding> findings)
    {
        var row = plan.Row;
        var elevation = row.ElevationMm ?? 0.0;
        if (plan.Action == PlanAction.Create)
        {
            var (created, note) = LevelBuilder.Create(document, elevation, row.Name);
            if (note is not null)
            {
                findings.Add(BridgeFinding.Of("Warning", row.Row, note));
            }

            LevelBuilder.SetStory(created, row.Story);
            return true;
        }

        if (plan.Key is not { } key || document.GetElement(new ElementId(key)) is not Level level)
        {
            findings.Add(BridgeFinding.Of("Error", row.Row, plan.Action == PlanAction.Rename
                ? "the level to rename vanished between planning and writing"
                : $"'{row.Name}' vanished between planning and writing"));
            return false;
        }

        if (plan.Action == PlanAction.Rename && LevelBuilder.Rename(level, row.Name) is { } refused)
        {
            findings.Add(BridgeFinding.Of("Warning", row.Row, refused));
        }

        LevelBuilder.Move(level, elevation);
        LevelBuilder.SetStory(level, row.Story);
        return true;
    }
}
