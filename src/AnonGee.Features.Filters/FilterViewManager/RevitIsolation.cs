using Autodesk.Revit.DB;

namespace AnonGee.Features.Filters.FilterViewManager;

/// <summary>How a multi-view isolate went in one view.</summary>
/// <param name="View">"Name [ViewType]".</param>
/// <param name="Count">Elements isolated.</param>
/// <param name="Why">Why nothing was, or "".</param>
public sealed record ViewReport(string View, int Count, string Why);

/// <summary>
/// Temporary hide/isolate in a view: what pressing a rule does. Nothing here writes to the
/// project in a way that survives the session, but Revit still wants a transaction.
/// Revit thread only.
/// </summary>
public static class RevitIsolation
{
    /// <summary>The transaction name of an isolate.</summary>
    public const string TransactionName = "AnonGee · Filter View Manager";

    // View types that have no graphics to isolate in. Compared by name so a type missing
    // from one Revit year cannot break the build of another.
    private static readonly HashSet<string> NotGraphical = new(StringComparer.Ordinal)
    {
        "Schedule", "ColumnSchedule", "PanelSchedule", "DrawingSheet", "Legend", "Report", "CostReport",
        "LoadsReport", "PresureLossReport", "ProjectBrowser", "SystemBrowser", "Internal", "Undefined",
    };

    /// <summary>Whether <paramref name="view"/> can take a temporary isolate, and why not.</summary>
    public static (bool Usable, string Why) CanIsolate(View? view)
    {
        if (view is null)
        {
            return (false, "there is no active view");
        }

        if (view.IsTemplate)
        {
            return (false, $"'{view.Name}' is a view template");
        }

        var kind = view.ViewType.ToString();
        return NotGraphical.Contains(kind) ? (false, $"a {kind} has no graphics to isolate") : (true, string.Empty);
    }

    /// <summary>"Name [ViewType]".</summary>
    public static string ViewLabel(View? view) => view is null ? "no view" : $"{view.Name} [{view.ViewType}]";

    /// <summary>Whether the view is under a temporary hide/isolate now.</summary>
    public static bool IsIsolated(View view)
    {
        ArgumentNullException.ThrowIfNull(view);
        return view.IsInTemporaryViewMode(TemporaryViewMode.TemporaryHideIsolate);
    }

    /// <summary>
    /// Resets any isolate standing in the view, then finds and isolates the matches, in one
    /// transaction.
    /// </summary>
    /// <remarks>
    /// Reset FIRST, then search: a collector scoped to the view sees only what the view shows,
    /// so a second Apply would otherwise search through the first one's isolate and report
    /// "nothing matched" about a model full of matches. Nothing matched rolls the reset back,
    /// so the view is left as it was.
    /// </remarks>
    /// <returns>The count isolated, why nothing was (or ""), and whether an earlier isolate was replaced.</returns>
    public static (int Count, string Message, bool Replaced) IsolateFresh(Document doc, View? view, Func<IReadOnlyList<long>> find)
    {
        ArgumentNullException.ThrowIfNull(doc);
        ArgumentNullException.ThrowIfNull(find);
        var (usable, why) = CanIsolate(view);
        if (!usable || view is null)
        {
            return (0, why, false);
        }

        var replaced = IsIsolated(view);
        using var transaction = new Transaction(doc, TransactionName);
        try
        {
            transaction.Start();
            if (replaced)
            {
                view.DisableTemporaryViewMode(TemporaryViewMode.TemporaryHideIsolate);
                doc.Regenerate();
            }

            var wanted = find();
            if (wanted.Count == 0)
            {
                transaction.RollBack();
                return (0, "nothing matched, so the view is unchanged", false);
            }

            view.IsolateElementsTemporary(wanted.Select(id => new ElementId(id)).ToList());
            transaction.Commit();
            return (wanted.Count, string.Empty, replaced);
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            RollBack(transaction);
            return (0, $"Revit refused the isolate: {ex.Message}", false);
        }
    }

    /// <summary>
    /// Isolates in several views at once, each with ITS OWN matches, in one transaction so one
    /// Undo puts every view back. Views that cannot take it are reported, not dropped.
    /// </summary>
    public static (int Done, IReadOnlyList<ViewReport> Reports) IsolateMany(Document doc, IReadOnlyList<View> views, Func<View, IReadOnlyList<long>> find)
    {
        ArgumentNullException.ThrowIfNull(doc);
        ArgumentNullException.ThrowIfNull(views);
        ArgumentNullException.ThrowIfNull(find);
        var reports = new List<ViewReport>();
        var usable = new List<View>();
        foreach (var view in views)
        {
            var (ok, why) = CanIsolate(view);
            if (ok)
            {
                usable.Add(view);
            }
            else
            {
                reports.Add(new ViewReport(ViewLabel(view), 0, why));
            }
        }

        if (usable.Count == 0)
        {
            return (0, reports);
        }

        var doable = new List<(View View, IReadOnlyList<long> Ids)>();
        using var transaction = new Transaction(doc, TransactionName);
        try
        {
            transaction.Start();
            var resetAny = false;
            foreach (var view in usable.Where(IsIsolated))
            {
                view.DisableTemporaryViewMode(TemporaryViewMode.TemporaryHideIsolate);
                resetAny = true;
            }

            if (resetAny)
            {
                doc.Regenerate();
            }

            foreach (var view in usable)
            {
                var wanted = find(view);
                if (wanted.Count == 0)
                {
                    reports.Add(new ViewReport(ViewLabel(view), 0, "nothing matched, so it is unchanged"));
                }
                else
                {
                    doable.Add((view, wanted));
                }
            }

            if (doable.Count == 0)
            {
                transaction.RollBack();
                return (0, reports);
            }

            foreach (var (view, ids) in doable)
            {
                view.IsolateElementsTemporary(ids.Select(id => new ElementId(id)).ToList());
            }

            transaction.Commit();
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            RollBack(transaction);
            reports.AddRange(usable.Select(v => new ViewReport(ViewLabel(v), 0, $"Revit refused the isolate: {ex.Message}")));
            return (0, reports);
        }

        reports.AddRange(doable.Select(d => new ViewReport(ViewLabel(d.View), d.Ids.Count, string.Empty)));
        return (doable.Count, reports);
    }

    /// <summary>Puts the view back (Revit's Reset Temporary Hide/Isolate).</summary>
    public static (bool Ok, string Message) Clear(Document doc, View? view)
    {
        ArgumentNullException.ThrowIfNull(doc);
        var (usable, why) = CanIsolate(view);
        if (!usable || view is null)
        {
            return (false, why);
        }

        if (!IsIsolated(view))
        {
            return (true, string.Empty);
        }

        using var transaction = new Transaction(doc, TransactionName + " (clear)");
        try
        {
            transaction.Start();
            view.DisableTemporaryViewMode(TemporaryViewMode.TemporaryHideIsolate);
            transaction.Commit();
            return (true, string.Empty);
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            RollBack(transaction);
            return (false, $"Revit refused to clear the view: {ex.Message}");
        }
    }

    private static void RollBack(Transaction transaction)
    {
        if (transaction.HasStarted() && !transaction.HasEnded())
        {
            transaction.RollBack();
        }
    }
}
