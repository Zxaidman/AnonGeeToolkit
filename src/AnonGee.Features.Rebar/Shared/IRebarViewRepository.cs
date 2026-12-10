using AnonGee.Revit.Documents;

namespace AnonGee.Features.Rebar.Shared;

/// <summary>A view the rebar visibility tools can work in.</summary>
/// <param name="Id">Element id.</param>
/// <param name="Name">View name.</param>
/// <param name="TypeLabel">"3D", "Structural Plan", "Section", ...</param>
/// <param name="Is3D">True for 3D views.</param>
/// <param name="HasTemplate">True when a view template controls the view.</param>
public sealed record RebarViewItem(long Id, string Name, string TypeLabel, bool Is3D, bool HasTemplate)
{
    /// <summary>"Level 1 [Structural Plan]".</summary>
    public string Label => $"{Name} [{TypeLabel}]";
}

/// <summary>What the rebar visibility windows show.</summary>
/// <param name="Document">The model the data came from.</param>
/// <param name="Views">Eligible views (plans, ceiling plans, structural plans, sections, elevations, 3D), sorted by name.</param>
/// <param name="ActiveViewId">The active view's id.</param>
/// <param name="RebarCount">Rebar the tool will change.</param>
/// <param name="SelectedRebarIds">The selected rebar when the tool works on the selection; null for every rebar in the model.</param>
public sealed record RebarViewSnapshot(
    DocumentKey Document,
    IReadOnlyList<RebarViewItem> Views,
    long ActiveViewId,
    int RebarCount,
    IReadOnlyList<long>? SelectedRebarIds);

/// <summary>What Copy Rebar Visibility changed.</summary>
/// <param name="Views">Target views processed.</param>
/// <param name="Hidden">Rebar hidden in a target view.</param>
/// <param name="Unhidden">Rebar unhidden in a target view.</param>
/// <param name="UnobscuredChanged">Rebar whose Unobscured setting changed in a target view.</param>
/// <param name="Failed">Changes Revit refused (details in the log).</param>
public sealed record CopyVisibilityResult(int Views, int Hidden, int Unhidden, int UnobscuredChanged, int Failed);

/// <summary>What Obscured Rebar changed.</summary>
/// <param name="Views">Views processed.</param>
/// <param name="Rebar">Rebar in scope.</param>
/// <param name="Unobscured">Rebar/view pairs newly set to Unobscured.</param>
/// <param name="DetailLevelChanged">Views whose detail level changed.</param>
/// <param name="SkippedTemplates">Views whose detail level was left alone because a template controls them.</param>
/// <param name="Failed">Changes Revit refused (details in the log).</param>
public sealed record UnobscureResult(int Views, int Rebar, int Unobscured, int DetailLevelChanged, int SkippedTemplates, int Failed);

/// <summary>
/// Reads views and rebar, and changes rebar visibility. Shared by Copy Rebar Visibility and
/// Obscured Rebar; the view models never touch the Revit API.
/// </summary>
public interface IRebarViewRepository
{
    /// <summary>Lists eligible views and counts rebar in the active model.</summary>
    /// <param name="preferSelection">Use the selected rebar when any is selected (Obscured Rebar).</param>
    Task<RebarViewSnapshot> LoadAsync(bool preferSelection);

    /// <summary>
    /// Copies each rebar's hidden state and Unobscured setting from <paramref name="sourceViewId"/>
    /// to every target view, in one transaction.
    /// </summary>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    Task<CopyVisibilityResult> CopyVisibilityAsync(DocumentKey document, long sourceViewId, IReadOnlyCollection<long> targetViewIds);

    /// <summary>
    /// Sets rebar Unobscured in each view and the view's detail level (Fine for 3D, Medium
    /// otherwise; views with a template are left alone), in one transaction.
    /// </summary>
    /// <param name="document">The model the window loaded from.</param>
    /// <param name="rebarIds">The rebar to change, or null for every rebar in the model.</param>
    /// <param name="viewIds">The views.</param>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    Task<UnobscureResult> MakeUnobscuredAsync(DocumentKey document, IReadOnlyCollection<long>? rebarIds, IReadOnlyCollection<long> viewIds);
}
