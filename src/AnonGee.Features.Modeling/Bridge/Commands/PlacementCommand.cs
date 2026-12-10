using System.Text.Json.Nodes;
using AnonGee.Core.Bridge;
using AnonGee.Core.Geometry2D;
using AnonGee.Core.Structural;
using AnonGee.Features.Modeling.Shared.Builders;
using AnonGee.Revit.Documents;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace AnonGee.Features.Modeling.Bridge.Commands;

/// <summary>The half of a placement command that is the same for every element.</summary>
/// <remarks>
/// <para>Ported from <c>commands/_placement.py</c>. Open the workbook, find the sheet, read the
/// unit, ask the model for its grids, locate every row, plan, and (unless this is a dry run)
/// write it as one undo step. What is left for a command to supply is the part that differs:
/// how to read its sheet, what the model already has, and how to place one.</para>
/// <para>It lives here rather than in each command because the parts that are easy to get
/// subtly wrong are all in this half: the transaction group, the dry run that has to report
/// exactly what a real run would do, the document that might not be open, the sheet that might
/// be missing. Five copies is five chances to get one of them wrong.</para>
/// </remarks>
internal abstract class PlacementCommand : IBridgeCommand
{
    /// <inheritdoc />
    public abstract string Name { get; }

    /// <summary>The sheet read when the job names none.</summary>
    protected abstract string SheetDefault { get; }

    /// <summary>What one element is called in notes ("column", "stair flight").</summary>
    protected abstract string What { get; }

    /// <summary>
    /// True for things that run between two intersections (beams, slabs, stairs), located with
    /// <see cref="Placement.LocateSpan"/> and planned with <see cref="Placement.PlanSpans"/>.
    /// </summary>
    protected virtual bool BetweenIntersections => false;

    /// <summary>For <see cref="Placement.Plan"/>: true matches on base level (columns), false on level (footings).</summary>
    protected virtual bool MatchOnBaseLevel => true;

    /// <summary>
    /// True when <see cref="Apply"/> opens its own transactions (stairs: <c>StairsEditScope</c>
    /// refuses to start while one is open). The group, and so the single undo step, is kept;
    /// what is lost is all-or-nothing, which the stair command reports.
    /// </summary>
    protected virtual bool OwnsTransactions => false;

    /// <summary>Reads the placement sheet.</summary>
    protected abstract (IReadOnlyList<PlacementRow> Rows, IReadOnlyList<ScheduleIssue> Issues) Parse(IReadOnlyList<IReadOnlyList<string>> grid, string sheet, SheetUnit units);

    /// <summary>What the model already has.</summary>
    protected abstract IReadOnlyList<ExistingPlacement> Existing(Document document);

    /// <summary>Writes the plans that write. Returns how many were written.</summary>
    protected abstract int Apply(Document document, IReadOnlyList<PlacementPlan> plans, PlacementContext context);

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
        var sheetName = BridgeWorkbook.SheetName(envelope, SheetDefault);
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
        var (rows, parseIssues) = Parse(grid, sheetName, units);
        findings.AddRange(BridgeFinding.FromIssues(parseIssues));

        // A column stands at one intersection; a beam runs between two. The grids are read once,
        // before anything is placed: asking Revit per row is the same answer ninety times over.
        var (intersection, gridNote) = Intersection(document);
        findings.AddRange(BridgeFinding.FromIssues(BetweenIntersections
            ? Placement.LocateSpan(rows, intersection, sheetName)
            : Placement.Locate(rows, intersection, sheetName)));

        var (plans, planIssues) = BetweenIntersections
            ? Placement.PlanSpans(rows, Existing(document), sheetName)
            : Placement.Plan(rows, Existing(document), sheetName, span: MatchOnBaseLevel);
        findings.AddRange(BridgeFinding.FromIssues(planIssues));
        var counts = Placement.Summarise(plans);
        summary["created"] = counts.Created;
        summary["modified"] = counts.Modified;
        summary["matched"] = counts.Matched;
        summary["blocked"] = counts.Blocked;
        summary["invalid"] = counts.Invalid;

        var doing = plans.Where(p => p.WillWrite).ToList();
        var reading = $"read as {WorkbookSheets.UnitText(units)}; {gridNote}";
        if (BridgeWorkbook.DryRun(envelope))
        {
            return new CommandAnswer(summary, findings, PlacementRules.DryRun(doing.Count, What, reading));
        }

        if (doing.Count == 0)
        {
            return new CommandAnswer(summary, findings, PlacementRules.NothingToDo(counts, What, reading));
        }

        var context = new PlacementContext(read.Sheets, units, sheetName, workbook, findings);
        var written = Write(document, doing, context);
        summary["written"] = written;
        return new CommandAnswer(summary, findings, PlacementRules.WhatHappened(written, doing.Count, What, reading));
    }

    /// <summary>
    /// One transaction group, assimilated: one undo step. A run that throws halfway is rolled
    /// back whole, because half a floor of columns is worse than none, and none is obvious.
    /// </summary>
    private int Write(Document document, IReadOnlyList<PlacementPlan> plans, PlacementContext context)
    {
        try
        {
            return document.ChangeAsOne($"AnonGee · Bridge {Name}", () => OwnsTransactions
                ? Apply(document, plans, context)
                : document.Change($"Place {What}s", () => Apply(document, plans, context)));
        }
        catch (Exception ex) when (ex is Autodesk.Revit.Exceptions.ApplicationException or InvalidOperationException or ArgumentException)
        {
            AnonGee.Core.Diagnostics.FileLog.Error($"Bridge {Name}: the run was rolled back", ex);
            context.Add("Error", null, $"the run was rolled back: {ex.Message}");
            return 0;
        }
    }

    /// <summary>The crossing function over the grids read once, and one sentence about them.</summary>
    private static (Func<string, string, (Point2? Point, string Note)> Cross, string Note) Intersection(Document document)
    {
        IReadOnlyDictionary<string, Grid> grids;
        try
        {
            grids = ModelDatum.Grids(document);
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            return ((_, _) => (null, $"the grids could not be read: {ex.Message}"), "no grids could be read");
        }

        return ((x, y) =>
        {
            var (point, note) = ModelDatum.IntersectionMm(grids, x, y);
            return (point, note ?? string.Empty);
        }, $"{grids.Count} grid(s) in the model");
    }

    /// <summary>Flattens grouped rows (beams, stairs) into rows.</summary>
    protected static (IReadOnlyList<PlacementRow> Rows, IReadOnlyList<ScheduleIssue> Issues) Flatten(
        (IReadOnlyList<IReadOnlyList<PlacementRow>> Groups, IReadOnlyList<ScheduleIssue> Issues) parsed) =>
        (parsed.Groups.SelectMany(g => g).ToList(), parsed.Issues);
}
