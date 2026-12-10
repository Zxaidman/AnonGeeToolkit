using System.Globalization;
using AnonGee.Core.Structural;

namespace AnonGee.Core.RcAutomation;

/// <summary>The statuses a planned host can have, as the window shows them.</summary>
public static class HostStatus
{
    /// <summary>Will be built or reinforced.</summary>
    public const string Create = "Create";

    /// <summary>A foundation already carries this mark; left alone.</summary>
    public const string Exists = "Exists";

    /// <summary>Already reinforced; left alone unless replacing.</summary>
    public const string HasRebar = "Has rebar";

    /// <summary>Nothing to do for it.</summary>
    public const string Skip = "Skip";

    /// <summary>Cannot be built as scheduled.</summary>
    public const string Invalid = "Invalid";

    /// <summary>The order the plan panel lists statuses in.</summary>
    public static readonly IReadOnlyList<string> PanelOrder = [Create, Exists, HasRebar, Skip, Invalid];

    /// <summary>Grid order: what needs attention first.</summary>
    public static int GridRank(string status) => status switch
    {
        Invalid => 0,
        HasRebar => 1,
        Skip => 2,
        Create => 3,
        _ => 9,
    };
}

/// <summary>What the model holds that the workbook will want. Read on Revit's thread, shown on the UI thread.</summary>
/// <param name="Title">Model title.</param>
/// <param name="Levels">Level names, sorted.</param>
/// <param name="BarTypes">Rebar bar type names, sorted.</param>
/// <param name="Footings">Structural foundations.</param>
/// <param name="FootingHosts">Of those, how many take rebar.</param>
/// <param name="Columns">Structural columns.</param>
/// <param name="ColumnHosts">Of those, how many take rebar.</param>
/// <param name="Marks">Distinct Mark values on foundations, sorted.</param>
/// <param name="Constraints">The constraint description of the first bar in the model.</param>
/// <param name="Cover">The cover parameter description of the first footing.</param>
/// <param name="ParametersPresent">Identity parameters bound to the right categories.</param>
/// <param name="ParametersMissing">Identity parameters that are not.</param>
public sealed record RcProbe(
    string Title,
    IReadOnlyList<string> Levels,
    IReadOnlyList<string> BarTypes,
    int Footings,
    int FootingHosts,
    int Columns,
    int ColumnHosts,
    IReadOnlyList<string> Marks,
    string Constraints,
    string Cover,
    IReadOnlyList<string> ParametersPresent,
    IReadOnlyList<string> ParametersMissing);

/// <summary>One planned host, as scalars (no Revit objects cross to the window).</summary>
/// <param name="Key">The footing's mark.</param>
/// <param name="TypeMark">Its schedule type.</param>
/// <param name="Category">"Footing".</param>
/// <param name="Status">A <see cref="HostStatus"/> value.</param>
/// <param name="Reason">Why, when it is not plain Create.</param>
/// <param name="Bars">Bars it would get.</param>
/// <param name="Elements">Revit elements those bars would be.</param>
/// <param name="Level">Its level name.</param>
public sealed record RcPlanRow(string Key, string TypeMark, string Category, string Status, string Reason, int Bars, int Elements, string Level);

/// <summary>A plan, as the window needs it.</summary>
/// <param name="Structure">True for "Create structure and reinforcement", false for "Reinforce existing".</param>
/// <param name="Rows">Every host.</param>
/// <param name="Bars">Bars the Create hosts would get.</param>
/// <param name="Elements">Revit elements those would be.</param>
/// <param name="MissingBarTypes">Scheduled sizes with no bar type, as "16 mm (T16)".</param>
/// <param name="Notes">What was resolved on the user's behalf (level matches and so on).</param>
/// <param name="Blockers">What stops the whole run.</param>
public sealed record RcPlan(
    bool Structure,
    IReadOnlyList<RcPlanRow> Rows,
    int Bars,
    int Elements,
    IReadOnlyList<string> MissingBarTypes,
    IReadOnlyList<string> Notes,
    IReadOnlyList<string> Blockers)
{
    /// <summary>Hosts considered.</summary>
    public int Hosts => Rows.Count;

    /// <summary>Hosts that would be built or reinforced.</summary>
    public int Creating => Rows.Count(r => r.Status == HostStatus.Create);

    /// <summary>Hosts per status.</summary>
    public IReadOnlyDictionary<string, int> ByStatus =>
        Rows.GroupBy(r => r.Status, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);

    /// <summary>True when Create can run: something to build, every bar size loaded, no blocker.</summary>
    public bool CanCreate => Creating > 0 && MissingBarTypes.Count == 0 && Blockers.Count == 0;
}

/// <summary>What a run did.</summary>
/// <param name="Structure">True when footings were created as well as reinforced.</param>
/// <param name="Footings">Footings created (structure mode).</param>
/// <param name="Hosts">Hosts reinforced.</param>
/// <param name="Elements">Rebar elements placed.</param>
/// <param name="Bars">Bars placed.</param>
/// <param name="Constrained">Handles tied to cover.</param>
/// <param name="ConstraintNotes">What could not be constrained.</param>
/// <param name="ConstraintFaces">Which face each end of a varying set found.</param>
/// <param name="Errors">What failed.</param>
/// <param name="Skipped">What was skipped.</param>
/// <param name="Notes">Everything else worth saying.</param>
public sealed record RcRunResult(
    bool Structure,
    int Footings,
    int Hosts,
    int Elements,
    int Bars,
    int Constrained,
    IReadOnlyList<string> ConstraintNotes,
    IReadOnlyList<string> ConstraintFaces,
    IReadOnlyList<string> Errors,
    IReadOnlyList<string> Skipped,
    IReadOnlyList<string> Notes);

/// <summary>
/// The RC Automation window's words: plan, probe, result and report texts, and status lines.
/// One builder for the panel and the exported report, so a failure the window mentions is
/// never left out of the file. Ported from the RC Automation <c>script.py</c> (0.7.0).
/// </summary>
public static class RcRunText
{
    /// <summary>The tool version the report names.</summary>
    public const string Version = "0.7.0";

    /// <summary>How many lines of a section the panel shows before "... and N more".</summary>
    public const int SectionLimit = 20;

    /// <summary>The modes that can write.</summary>
    public static readonly IReadOnlyList<RcMode> BuildableModes = [RcMode.CreateAll, RcMode.RebarOnly];

    /// <summary>True when <paramref name="mode"/> can write to the model.</summary>
    public static bool CanBuild(RcMode mode) => BuildableModes.Contains(mode);

    /// <summary>What the status bar, report and probe all say about a mode that only reports.</summary>
    public static string ModeNotBuilt(RcMode mode) =>
        $"'{RcWorkbook.Label(mode)}' is not built yet — it resolves differences against a model rather than building anything, "
        + "and acting on them is deliberately report-only. Use 'Create structure and reinforcement' or 'Reinforce existing structure' to build.";

    /// <summary>A scheduled bar size the model lacks, as "16 mm (T16)".</summary>
    public static string MissingBarType(double? diameterMm, string? name) =>
        $"{ScheduleText.G(diameterMm ?? 0)} mm{(string.IsNullOrEmpty(name) ? string.Empty : $" ({name})")}";

    /// <summary>Repeated lines as "3x line", in first-seen order.</summary>
    public static IReadOnlyList<string> Collapse(IEnumerable<string> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var order = new List<string>();
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            if (!counts.TryGetValue(entry, out var count))
            {
                order.Add(entry);
            }

            counts[entry] = count + 1;
        }

        return order.Select(t => counts[t] == 1 ? t : $"{counts[t]}x {t}").ToList();
    }

    /// <summary>
    /// The status line after Load: what the schedule would build, plus why it cannot run yet.
    /// Returns the text and whether it is an error.
    /// </summary>
    public static (string Text, bool IsError) DescribeWorkbook(WorkbookData? workbook, IReadOnlyList<ScheduleIssue> issues, RcMode mode)
    {
        ArgumentNullException.ThrowIfNull(issues);
        if (workbook is null || workbook.IsEmpty())
        {
            return ("Nothing was read from the workbook.", true);
        }

        int bars = 0, elements = 0, varying = 0;
        foreach (var footing in workbook.FootingTypes)
        {
            foreach (var plan in RebarSpec.PlanFooting(footing, workbook.FootingRebarFor(footing.TypeMark)))
            {
                bars += plan.Count;
                elements += plan.ElementCount;
                if (plan.Bars.Count > 0 && !plan.Uniform)
                {
                    varying++;
                }
            }
        }

        var summary = workbook.Summary();
        var note = varying > 0 ? $" {varying} layer(s) vary in length and would be placed as individual bars." : string.Empty;
        var blocked = ScheduleIssues.HasErrors(issues);
        var tail = blocked ? "  Errors must be fixed before a run." : CanBuild(mode) ? string.Empty : "  " + ModeNotBuilt(mode);
        return ($"{summary.FootingTypes} footing types, {summary.ColumnTypes} column types. {bars} footing bars would be placed as {elements} element(s).{note}{tail}",
            blocked || !CanBuild(mode));
    }

    /// <summary>The status line after a plan. Returns the text and whether it is an error.</summary>
    public static (string Text, bool IsError) PlanStatus(RcPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (plan.Blockers.Count > 0)
        {
            return (plan.Blockers[0], true);
        }

        if (plan.MissingBarTypes.Count > 0)
        {
            return ($"{plan.Creating} footing(s) ready, but these bar sizes are not loaded: {string.Join(", ", plan.MissingBarTypes)}.", true);
        }

        if (plan.Creating > 0)
        {
            return ($"{plan.Creating} of {plan.Hosts} footing(s) would be {(plan.Structure ? "created and reinforced" : "reinforced")} with {plan.Bars} bar(s) as {plan.Elements} element(s). Nothing written yet.", false);
        }

        return ("Nothing is ready to build — the panel says why for each.", true);
    }

    /// <summary>The plan panel.</summary>
    public static string PlanText(RcPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var lines = new List<string>();
        if (plan.Blockers.Count > 0)
        {
            lines.Add("Blocked");
            lines.AddRange(plan.Blockers.Select(b => "  " + b));
            lines.Add(string.Empty);
        }

        lines.Add($"{plan.Hosts} footing(s) {(plan.Structure ? "scheduled" : "matched")}");
        lines.Add(string.Empty);
        var byStatus = plan.ByStatus;
        foreach (var status in HostStatus.PanelOrder)
        {
            if (byStatus.GetValueOrDefault(status) is var count and > 0)
            {
                lines.Add($"  {status,-10} {count}");
            }
        }

        lines.Add(string.Empty);
        lines.Add($"Would place {plan.Bars} bar(s) as {plan.Elements} Revit element(s).");
        if (plan.Notes.Count > 0)
        {
            lines.Add(string.Empty);
            lines.Add("Resolved for you");
            lines.AddRange(plan.Notes.Take(12).Select(n => "  " + n));
        }

        if (plan.MissingBarTypes.Count > 0)
        {
            lines.Add(string.Empty);
            lines.Add("No RebarBarType loaded for:");
            lines.AddRange(plan.MissingBarTypes.Select(m => "  " + m));
            lines.Add(string.Empty);
            lines.Add("Load these into the project and plan again.");
        }

        lines.Add(string.Empty);
        lines.Add("Nothing has been written.");
        return string.Join("\n", lines);
    }

    /// <summary>The plan rows in grid order (worst first, then by key), with their grid message.</summary>
    public static IReadOnlyList<(RcPlanRow Row, string Message)> PlanGridRows(RcPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return plan.Rows
            .OrderBy(r => HostStatus.GridRank(r.Status))
            .ThenBy(r => r.Key, StringComparer.Ordinal)
            .Select(r => (r, $"{r.Key} — {(r.Reason.Length > 0 ? r.Reason : $"{r.Bars} bar(s) as {r.Elements} element(s)")}"))
            .ToList();
    }

    /// <summary>The confirmation question before Create.</summary>
    public static string ConfirmCreate(RcPlan plan, bool replace)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var question = plan.Structure
            ? $"Create {plan.Creating} footing(s) and reinforce them?\n\n{plan.Bars} bar(s) as {plan.Elements} Revit element(s).\nA footing whose mark is already in the model is left alone."
            : $"Place reinforcement into {plan.Creating} footing(s)?\n\n{plan.Bars} bar(s) as {plan.Elements} Revit element(s).\n"
              + (replace ? "Bars this tool placed earlier will be replaced." : "Footings that already carry reinforcement are left alone.");
        return question + "\n\nThis lands as a single undo step.";
    }

    /// <summary>The status line after a run. Returns the text and whether it is an error.</summary>
    public static (string Text, bool IsError) ResultStatus(RcRunResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var parts = new List<string>
        {
            result.Structure
                ? $"Created {result.Footings} footing(s) with {result.Elements} element(s) — {result.Bars} bar(s)."
                : $"Placed {result.Elements} element(s) — {result.Bars} bar(s) — into {result.Hosts} footing(s).",
        };
        if (result.Skipped.Count > 0)
        {
            parts.Add($"{result.Skipped.Count} skipped.");
        }

        if (result.Errors.Count > 0)
        {
            parts.Add($"{result.Errors.Count} failed.");
        }

        return (string.Join(" ", parts), result.Errors.Count > 0);
    }

    /// <summary>What the run did, as the panel and the report both show it.</summary>
    public static IReadOnlyList<string> ResultLines(RcRunResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var lines = new List<string>
        {
            result.Structure
                ? $"Created {result.Footings} footing(s), and {result.Elements} set(s) — {result.Bars} bar(s) — in them."
                : $"Placed {result.Elements} set(s) — {result.Bars} bar(s) — into {result.Hosts} footing(s).",
            string.Empty,
            "One undo step — Ctrl+Z reverses the whole run.",
            string.Empty,
        };
        if (result.Constrained > 0)
        {
            lines.Add($"{result.Constrained} bar handle(s) tied to the host's cover — editing a footing updates its reinforcement.");
            lines.Add(string.Empty);
        }

        if (result.ConstraintFaces.Count > 0)
        {
            lines.Add("Varying sets, and the cover face each end found");
            lines.AddRange(result.ConstraintFaces.Take(SectionLimit).Select(f => "  " + f));
            if (result.ConstraintFaces.Count > SectionLimit)
            {
                lines.Add($"  ... and {result.ConstraintFaces.Count - SectionLimit} more");
            }

            lines.Add(string.Empty);
        }

        foreach (var (label, entries) in new[]
                 {
                     ("Not constrained", result.ConstraintNotes),
                     ("Notes", result.Notes),
                     ("Skipped", result.Skipped),
                     ("Failed", result.Errors),
                 })
        {
            if (entries.Count == 0)
            {
                continue;
            }

            var collapsed = Collapse(entries);
            lines.Add($"{label} ({entries.Count})");
            lines.AddRange(collapsed.Take(SectionLimit).Select(e => "  " + e));
            if (collapsed.Count > SectionLimit)
            {
                lines.Add($"  ... and {collapsed.Count - SectionLimit} more");
            }

            lines.Add(string.Empty);
        }

        if (result.ConstraintNotes.Count > 0)
        {
            lines.Add("The bars are placed correctly either way; what is lost is the automatic updating.");
        }

        return lines;
    }

    /// <summary>The probe panel.</summary>
    public static string ProbeText(RcProbe probe, WorkbookData? workbook, RcMode mode)
    {
        ArgumentNullException.ThrowIfNull(probe);
        var wanted = WantedLevels(workbook);
        var lines = new List<string> { $"Model: {probe.Title}", string.Empty, $"Levels ({probe.Levels.Count})" };
        lines.AddRange(probe.Levels.Select(n => $"  {n}{(workbook is not null && wanted.Contains(n) ? "   <- named by the workbook" : string.Empty)}"));
        lines.Add(string.Empty);
        lines.Add($"Rebar bar types ({probe.BarTypes.Count})");
        lines.AddRange(probe.BarTypes.Count > 0 ? probe.BarTypes.Select(n => "  " + n) : ["    none loaded"]);
        lines.AddRange(MissingLevelLines(probe.Levels, workbook));
        lines.Add(string.Empty);
        lines.Add($"Structural foundations: {probe.Footings} ({probe.FootingHosts} can host rebar)");
        if (probe.Footings > 0 && probe.FootingHosts < probe.Footings)
        {
            lines.Add($"  {probe.Footings - probe.FootingHosts} cannot — a floor has to be flagged structural");
        }

        lines.Add($"Structural columns: {probe.Columns} ({probe.ColumnHosts} can host rebar)");
        lines.Add(string.Empty);
        lines.Add(MarkReport(probe.Marks, workbook));
        if (probe.Cover.Length > 0)
        {
            lines.Add(string.Empty);
            lines.Add("Cover parameters on an existing footing");
            lines.Add(probe.Cover);
        }

        if (probe.Constraints.Length > 0)
        {
            lines.Add(string.Empty);
            lines.Add("Rebar constraints on this build");
            lines.Add(probe.Constraints);
        }

        lines.Add(string.Empty);
        lines.Add("Identity parameters");
        lines.AddRange(probe.ParametersPresent.Select(n => $"  {n} — bound, will be filled"));
        lines.AddRange(probe.ParametersMissing.Select(n => $"  {n} — not in this project"));
        if (probe.ParametersMissing.Count > 0)
        {
            lines.Add("  Parameters: 'Create missing, then fill' adds the missing ones as shared parameters bound to Structural Foundations and Structural Rebar; 'Fill where present' leaves them out.");
        }

        var verdict = Verdict(probe.Footings, probe.Columns, probe.FootingHosts, mode);
        if (verdict.Length > 0)
        {
            lines.Add(string.Empty);
            lines.Add(verdict);
        }

        return string.Join("\n", lines);
    }

    /// <summary>What the probe adds up to, in a sentence, or "".</summary>
    public static string Verdict(int footings, int columns, int footingHosts, RcMode mode)
    {
        if (footings == 0 && columns == 0)
        {
            return mode switch
            {
                RcMode.CreateAll => "This model has no footings or columns yet — which is what this mode is for. Plan, and it will say what it would build.",
                RcMode.RebarOnly => "This model has no footings or columns, so there is nothing to reinforce. Model the structure first, or wait for the release that creates it from the placement sheets.",
                _ => ModeNotBuilt(mode),
            };
        }

        if (!CanBuild(mode))
        {
            return ModeNotBuilt(mode);
        }

        return footings > 0 && footingHosts == 0
            ? $"None of the {footings} foundation(s) can host reinforcement — a floor has to be flagged structural before Revit will put a bar in it."
            : string.Empty;
    }

    /// <summary>
    /// Which of the workbook's levels resolve, through the same matcher the run uses (a plain
    /// set difference called "Foundation" missing from a model holding "00 FOUNDATION LVL.").
    /// </summary>
    public static IReadOnlyList<string> MissingLevelLines(IReadOnlyList<string> modelLevels, WorkbookData? workbook)
    {
        ArgumentNullException.ThrowIfNull(modelLevels);
        if (workbook is null)
        {
            return [];
        }

        var wanted = WantedLevels(workbook).Where(n => n.Length > 0).ToList();
        if (wanted.Count == 0)
        {
            return [];
        }

        var map = NameMatcher.BuildMap(modelLevels, wanted, workbook.LevelMap);
        var lines = new List<string>();
        if (map.Resolved.Count > 0)
        {
            lines.Add(string.Empty);
            lines.Add("Levels the workbook asks for");
            lines.AddRange(map.Resolved.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"  {p.Key} → {p.Value}"));
        }

        lines.AddRange(map.Notes
            .Where(n => n.Contains("mapped to", StringComparison.Ordinal) || n.Contains("does not have", StringComparison.Ordinal))
            .Select(n => "  " + n));
        if (map.Missing.Count > 0)
        {
            lines.Add(string.Empty);
            lines.Add($"Could not be matched ({map.Missing.Count})");
            lines.AddRange(map.Missing.Select(m => "  " + m));
            lines.Add("  (add a LEVELS sheet, or rename the level)");
        }

        return lines;
    }

    /// <summary>Which scheduled footing marks the model already has.</summary>
    public static string MarkReport(IReadOnlyCollection<string> modelMarks, WorkbookData? workbook)
    {
        ArgumentNullException.ThrowIfNull(modelMarks);
        if (workbook is null)
        {
            return "Load a workbook to compare marks.";
        }

        var scheduled = workbook.FootingPlacements.Select(p => p.Mark).Where(m => m.Length > 0).ToHashSet(StringComparer.Ordinal);
        if (scheduled.Count == 0)
        {
            return "No footing placement marks in the workbook to compare.";
        }

        var inModel = modelMarks.ToHashSet(StringComparer.Ordinal);
        var found = scheduled.Count(inModel.Contains);
        var missing = scheduled.Where(m => !inModel.Contains(m)).Order(StringComparer.Ordinal).ToList();
        var lines = new List<string> { $"Footing marks: {found} of {scheduled.Count} scheduled marks are in the model" };
        if (missing.Count > 0)
        {
            lines.Add($"  not in the model: {string.Join(", ", missing.Take(12))}");
            if (missing.Count > 12)
            {
                lines.Add($"  ... and {missing.Count - 12} more");
            }
        }

        return string.Join("\n", lines);
    }

    /// <summary>The "N errors / N warnings / N notes" footer counts.</summary>
    public static (string Errors, string Warnings, string Notes) Counts(IEnumerable<ScheduleIssue> issues)
    {
        var counts = ScheduleIssues.CountBySeverity(issues);
        return ($"{counts.GetValueOrDefault(IssueSeverity.Error)} errors",
            $"{counts.GetValueOrDefault(IssueSeverity.Warning)} warnings",
            $"{counts.GetValueOrDefault(IssueSeverity.Info)} notes");
    }

    /// <summary>The exported report.</summary>
    public static string Report(string workbookPath, RcMode mode, IReadOnlyList<ScheduleIssue> issues, RcRunResult? lastResult, RcProbe? probe, WorkbookData? workbook, bool createdAnything)
    {
        ArgumentNullException.ThrowIfNull(issues);
        var lines = new List<string>
        {
            $"AnonGee RC Automation {Version}",
            $"Workbook: {workbookPath?.Trim()}",
            $"Mode: {RcWorkbook.Label(mode)}",
            string.Empty,
        };
        if (!CanBuild(mode))
        {
            lines.Add(ModeNotBuilt(mode));
            lines.Add(string.Empty);
        }

        var counts = ScheduleIssues.CountBySeverity(issues);
        lines.Add(string.Create(CultureInfo.InvariantCulture,
            $"{counts.GetValueOrDefault(IssueSeverity.Error)} errors, {counts.GetValueOrDefault(IssueSeverity.Warning)} warnings, {counts.GetValueOrDefault(IssueSeverity.Info)} notes"));
        lines.Add(string.Empty);
        lines.AddRange(issues.Select(i => $"[{i.SeverityText}] {i}"));
        if (lastResult is not null)
        {
            lines.Add(string.Empty);
            lines.Add("What the run did");
            lines.AddRange(ResultLines(lastResult));
        }

        if (probe is not null)
        {
            lines.Add(string.Empty);
            lines.Add(ProbeText(probe, workbook, mode));
        }

        lines.Add(string.Empty);
        lines.Add(createdAnything ? "Reinforcement was placed. Ctrl+Z reverses the run." : "Nothing in the model was changed.");
        return string.Join("\n", lines);
    }

    /// <summary>The report's file name beside the workbook: "&lt;stem&gt;_rc_report.txt".</summary>
    public static string ReportFileName(string? workbookPath)
    {
        var stem = Path.GetFileNameWithoutExtension((workbookPath ?? string.Empty).Trim());
        return $"{(stem.Length > 0 ? stem : "workbook")}_rc_report.txt";
    }

    private static HashSet<string> WantedLevels(WorkbookData? workbook)
    {
        var wanted = new HashSet<string>(StringComparer.Ordinal);
        if (workbook is null)
        {
            return wanted;
        }

        foreach (var row in workbook.FootingPlacements)
        {
            wanted.Add(row.Level);
        }

        foreach (var row in workbook.ColumnPlacements)
        {
            wanted.Add(row.BaseLevel);
            wanted.Add(row.TopLevel);
        }

        return wanted;
    }
}
