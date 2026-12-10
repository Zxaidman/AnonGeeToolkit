namespace AnonGee.Core.Links;

/// <summary>What kind of file a link points to.</summary>
public enum LinkKind
{
    /// <summary>A linked Revit model (RevitLinkType).</summary>
    Revit,

    /// <summary>A linked or imported CAD file: DWG, DXF, DGN, SKP... (CADLinkType).</summary>
    Cad,
}

/// <summary>
/// Load state of a link, as the user knows it from Revit's Manage Links dialog.
/// </summary>
/// <remarks>
/// Mirrors <c>Autodesk.Revit.DB.LinkedFileStatus</c> without depending on the Revit API, so
/// the rules in <see cref="LinkRules"/> can be tested anywhere. <see cref="UnloadedForMe"/> is
/// Revit's "LocallyUnloaded": unloaded for this user only, in a workshared local copy.
/// </remarks>
public enum LinkStatus
{
    /// <summary>Loaded and current.</summary>
    Loaded,

    /// <summary>Unloaded for everyone.</summary>
    Unloaded,

    /// <summary>Unloaded only for the current user (workshared models).</summary>
    UnloadedForMe,

    /// <summary>The file is not at its saved path.</summary>
    NotFound,

    /// <summary>The link instance sits on a workset that is closed.</summary>
    ClosedWorkset,

    /// <summary>The linked model was saved in an older Revit and can be upgraded.</summary>
    NeedsUpgrade,

    /// <summary>A CAD file imported into the model: there is no file to reload.</summary>
    Imported,

    /// <summary>Revit reports the reference as invalid.</summary>
    Invalid,
}

/// <summary>
/// One external file in the model (one link type) and its instances, as plain data.
/// </summary>
/// <param name="TypeId">The RevitLinkType / CADLinkType element id.</param>
/// <param name="Name">The type name Revit shows (usually the file name).</param>
/// <param name="Kind">Revit model or CAD file.</param>
/// <param name="Status">Load state.</param>
/// <param name="Path">Full path as Revit shows it (local, server or cloud); empty for imports.</param>
/// <param name="IsNested">True for a link inside another link (Revit only); Revit lets only top-level links be changed.</param>
/// <param name="InstanceIds">Every placed instance of the type in this model.</param>
/// <param name="PinnedCount">How many of the instances are pinned.</param>
/// <param name="InViewCount">How many instances the active view can hide or show.</param>
/// <param name="HiddenInViewCount">How many of those are hidden in the active view.</param>
public sealed record LinkInfo(
    long TypeId,
    string Name,
    LinkKind Kind,
    LinkStatus Status,
    string Path,
    bool IsNested,
    IReadOnlyList<long> InstanceIds,
    int PinnedCount,
    int InViewCount,
    int HiddenInViewCount)
{
    /// <summary>Number of placed instances.</summary>
    public int InstanceCount => InstanceIds.Count;

    /// <summary>Pinned state over all instances.</summary>
    public Coverage Pinned => Coverages.Of(PinnedCount, InstanceCount);

    /// <summary>Hidden state over the instances the active view can show.</summary>
    public Coverage HiddenInView => Coverages.Of(HiddenInViewCount, InViewCount);

    /// <summary>"Revit" or "CAD".</summary>
    public string KindLabel => LinkRules.Label(Kind);

    /// <summary>The status as the window shows it.</summary>
    public string StatusLabel => LinkRules.Label(Status);

    /// <summary>"All", "None", "1 of 2" or a dash when nothing is placed.</summary>
    public string PinnedText => LinkRules.Describe(Pinned, PinnedCount, InstanceCount);

    /// <summary>"Shown", "Hidden", "1 of 2 hidden" or a dash when not in the active view.</summary>
    public string InViewText => HiddenInView switch
    {
        Coverage.NotApplicable => "—",
        Coverage.None => "Shown",
        Coverage.All => "Hidden",
        _ => $"{HiddenInViewCount} of {InViewCount} hidden",
    };

    /// <summary>True when the link needs attention (not loaded, missing, invalid).</summary>
    public bool HasProblem => Status is LinkStatus.NotFound or LinkStatus.Invalid or LinkStatus.Unloaded
        or LinkStatus.UnloadedForMe or LinkStatus.ClosedWorkset or LinkStatus.NeedsUpgrade;
}

/// <summary>How many of a set have a property: none, some or all. Empty sets are <see cref="NotApplicable"/>.</summary>
public enum Coverage
{
    /// <summary>The set is empty.</summary>
    NotApplicable,

    /// <summary>None of them.</summary>
    None,

    /// <summary>Some but not all.</summary>
    Some,

    /// <summary>All of them.</summary>
    All,
}

/// <summary>Works out a <see cref="Coverage"/>.</summary>
public static class Coverages
{
    /// <summary>Coverage of <paramref name="count"/> out of <paramref name="total"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is negative or above <paramref name="total"/>.</exception>
    public static Coverage Of(int count, int total)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, total);
        return total == 0 ? Coverage.NotApplicable
            : count == 0 ? Coverage.None
            : count == total ? Coverage.All
            : Coverage.Some;
    }
}

/// <summary>The Revit Links category in the active view: the setting the old Toggle Links button flipped.</summary>
/// <param name="CanHide">False in views where the category cannot be hidden (schedules, sheets...).</param>
/// <param name="IsHidden">True when the category is hidden.</param>
/// <param name="ControllingTemplate">The name of the view template that locks the setting, or null.</param>
public sealed record LinksCategoryState(bool CanHide, bool IsHidden, string? ControllingTemplate)
{
    /// <summary>The state in a view where the category cannot be changed.</summary>
    public static LinksCategoryState NotApplicable { get; } = new(false, false, null);
}
