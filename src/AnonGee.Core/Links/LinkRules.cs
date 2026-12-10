using System.Globalization;
using AnonGee.Core.Text;

namespace AnonGee.Core.Links;

/// <summary>Everything Link Manager can do to a link.</summary>
public enum LinkAction
{
    /// <summary>Load again from the saved path (or restore a link unloaded for me).</summary>
    Reload,

    /// <summary>Load from a different file.</summary>
    ReloadFrom,

    /// <summary>Unload for every user.</summary>
    Unload,

    /// <summary>Unload for the current user only (workshared local copies).</summary>
    UnloadForMe,

    /// <summary>Pin every instance.</summary>
    Pin,

    /// <summary>Unpin every instance.</summary>
    Unpin,

    /// <summary>Hide every instance in the active view.</summary>
    Hide,

    /// <summary>Show every instance in the active view.</summary>
    Show,
}

/// <summary>
/// Which actions apply to which links, and how links are described. Pure rules shared by
/// the window (to enable buttons and explain skips) and the Revit repository (to skip early).
/// </summary>
/// <remarks>
/// The rules follow the Revit API contract (RevitAPI.xml 2025): Reload, LoadFrom, Unload and
/// UnloadLocally work on top-level Revit links only; UnloadLocally only in a workshared model;
/// CAD links can be reloaded, and reloaded from a new path only when they are DWG
/// (<c>CADLinkType.LoadFrom(string)</c>); the API has no way to unload a CAD link.
/// </remarks>
public static class LinkRules
{
    /// <summary>
    /// Why <paramref name="action"/> cannot be applied to <paramref name="link"/>, or null when it can.
    /// </summary>
    /// <param name="action">The action.</param>
    /// <param name="link">The link.</param>
    /// <param name="isWorkshared">True when the open model is workshared.</param>
    public static string? WhyNot(LinkAction action, LinkInfo link, bool isWorkshared)
    {
        ArgumentNullException.ThrowIfNull(link);
        if (link.IsNested)
        {
            return "nested links are changed from their parent link";
        }

        return action switch
        {
            LinkAction.Reload => link.Status switch
            {
                LinkStatus.Imported => "imported, not linked",
                LinkStatus.ClosedWorkset => "its workset is closed",
                LinkStatus.Invalid => "Revit reports the link as invalid",
                _ => null,
            },
            LinkAction.ReloadFrom => link.Status == LinkStatus.Imported ? "imported, not linked"
                : link.Kind == LinkKind.Cad && !IsDwg(link.Path) ? "only DWG links can be reloaded from a new file"
                : link.Status == LinkStatus.ClosedWorkset ? "its workset is closed"
                : null,
            LinkAction.Unload => link.Kind == LinkKind.Cad ? "the Revit API cannot unload CAD links"
                : link.Status is LinkStatus.Loaded or LinkStatus.NeedsUpgrade ? null
                : "not loaded",
            LinkAction.UnloadForMe => link.Kind == LinkKind.Cad ? "the Revit API cannot unload CAD links"
                : !isWorkshared ? "the model is not workshared"
                : link.Status is LinkStatus.Loaded or LinkStatus.NeedsUpgrade ? null
                : "not loaded",
            LinkAction.Pin => link.InstanceCount == 0 ? "not placed"
                : link.Pinned == Coverage.All ? "already pinned"
                : null,
            LinkAction.Unpin => link.InstanceCount == 0 ? "not placed"
                : link.Pinned == Coverage.None ? "already unpinned"
                : null,
            LinkAction.Hide => link.InViewCount == 0 ? "not in the active view"
                : link.HiddenInView == Coverage.All ? "already hidden"
                : null,
            LinkAction.Show => link.InViewCount == 0 ? "not in the active view"
                : link.HiddenInView == Coverage.None ? "already shown"
                : null,
            _ => throw new ArgumentOutOfRangeException(nameof(action), action, null),
        };
    }

    /// <summary>True when <paramref name="action"/> can be applied to <paramref name="link"/>.</summary>
    public static bool Can(LinkAction action, LinkInfo link, bool isWorkshared) =>
        WhyNot(action, link, isWorkshared) is null;

    /// <summary>
    /// True when the action clears Revit's Undo history. Revit link loading and unloading
    /// regenerates the model outside any transaction, so Ctrl+Z cannot reverse it.
    /// </summary>
    public static bool ClearsUndo(LinkAction action, LinkKind kind) =>
        kind == LinkKind.Revit && action is LinkAction.Reload or LinkAction.ReloadFrom or LinkAction.Unload or LinkAction.UnloadForMe;

    /// <summary>The status as the window shows it ("Not found").</summary>
    public static string Label(LinkStatus status) => status switch
    {
        LinkStatus.Loaded => "Loaded",
        LinkStatus.Unloaded => "Unloaded",
        LinkStatus.UnloadedForMe => "Unloaded for me",
        LinkStatus.NotFound => "Not found",
        LinkStatus.ClosedWorkset => "Closed workset",
        LinkStatus.NeedsUpgrade => "Needs upgrade",
        LinkStatus.Imported => "Imported",
        LinkStatus.Invalid => "Invalid",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };

    /// <summary>The kind as the window shows it.</summary>
    public static string Label(LinkKind kind) => kind == LinkKind.Revit ? "Revit" : "CAD";

    /// <summary>"All", "None", "2 of 3"; a dash when there is nothing to count.</summary>
    public static string Describe(Coverage coverage, int count, int total) => coverage switch
    {
        Coverage.NotApplicable => "—",
        Coverage.None => "None",
        Coverage.All => "All",
        _ => string.Create(CultureInfo.InvariantCulture, $"{count} of {total}"),
    };

    /// <summary>"5 Revit links · 2 CAD files · 1 needs attention".</summary>
    public static string Summarise(IReadOnlyCollection<LinkInfo> links)
    {
        ArgumentNullException.ThrowIfNull(links);
        var revit = links.Count(l => l.Kind == LinkKind.Revit);
        var cad = links.Count(l => l.Kind == LinkKind.Cad);
        var problems = links.Count(l => l.HasProblem);
        var text = $"{Plural.Of(revit, "Revit link")} · {Plural.Of(cad, "CAD file")}";
        return problems == 0 ? text : $"{text} · {problems} {(problems == 1 ? "needs" : "need")} attention";
    }

    /// <summary>The Open dialog filter for picking a new file for <paramref name="kind"/>.</summary>
    public static string FileFilter(LinkKind kind) =>
        kind == LinkKind.Revit ? "Revit model|*.rvt" : "AutoCAD drawing|*.dwg";

    private static bool IsDwg(string path) =>
        path.EndsWith(".dwg", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Which links the list shows (the search box is handled by the list itself).</summary>
/// <param name="Kind">Only this kind, or null for both.</param>
/// <param name="ProblemsOnly">Only links that need attention.</param>
public sealed record LinkFilter(LinkKind? Kind, bool ProblemsOnly)
{
    /// <summary>Shows everything.</summary>
    public static LinkFilter All { get; } = new(null, false);

    /// <summary>True when <paramref name="link"/> passes the filter.</summary>
    public bool Matches(LinkInfo link)
    {
        ArgumentNullException.ThrowIfNull(link);
        return (Kind is null || link.Kind == Kind) && (!ProblemsOnly || link.HasProblem);
    }
}
