using AnonGee.Core.Geometry3D;
using AnonGee.Core.SectionBoxes;
using AnonGee.Revit.Documents;

namespace AnonGee.Features.Views.SectionBox;

/// <summary>What kind of view is active, as far as Section and Callout Box cares.</summary>
public enum ActiveViewKind
{
    /// <summary>A 3D view that can take a section box.</summary>
    ThreeD,

    /// <summary>A plan, section, elevation or detail view: callouts can be drawn in it.</summary>
    CalloutHost,

    /// <summary>Anything else (sheet, schedule, drafting view, template).</summary>
    Other,
}

/// <summary>The view active in Revit.</summary>
/// <param name="Id">Element id.</param>
/// <param name="Name">View name.</param>
/// <param name="Kind">What the tool can do with it.</param>
public sealed record ActiveViewInfo(long Id, string Name, ActiveViewKind Kind)
{
    /// <summary>"Level 1 (plan)" style text for the window.</summary>
    public string Describe() => Kind switch
    {
        ActiveViewKind.ThreeD => $"{Name} (3D)",
        ActiveViewKind.CalloutHost => Name,
        _ => $"{Name} (no callouts here)",
    };
}

/// <summary>The elements or rooms a box is fitted around, read from the model.</summary>
/// <param name="Document">The model they belong to.</param>
/// <param name="Kind">Elements or rooms.</param>
/// <param name="Sources">Their outlines and heights.</param>
/// <param name="ViewNames">Every view name in the model, for unique naming.</param>
/// <param name="ActiveView">The view active when they were read.</param>
public sealed record BoxSelection(
    DocumentKey Document,
    BoxSourceKind Kind,
    IReadOnlyList<BoxSource> Sources,
    IReadOnlyList<string> ViewNames,
    ActiveViewInfo ActiveView);

/// <summary>What Create should do.</summary>
/// <param name="Options">The user's choices.</param>
/// <param name="Boxes">The planned views, fitted and named.</param>
/// <param name="ReuseActive3D">Put the box on the active 3D view instead of a new one (3D, one box only).</param>
/// <param name="OpenFirst">Open the first new 3D view or section afterwards.</param>
/// <param name="Callouts">Callout only: every box in every view it is drawn in. <paramref name="Boxes"/> is then not drawn itself.</param>
public sealed record BoxRequest(
    SectionBoxOptions Options,
    IReadOnlyList<PlannedBox> Boxes,
    bool ReuseActive3D,
    bool OpenFirst,
    IReadOnlyList<PlannedCallout>? Callouts = null);

/// <summary>What Create did.</summary>
/// <param name="Created">Names of the views made or changed.</param>
/// <param name="Failures">One line per box that could not be made.</param>
/// <param name="Opened">Name of the view opened afterwards, if any.</param>
public sealed record BoxOutcome(IReadOnlyList<string> Created, IReadOnlyList<string> Failures, string? Opened);

/// <summary>
/// Reads selections and makes views for Section and Callout Box. The view model only uses this
/// interface, so it never touches the Revit API and is tested with a fake.
/// </summary>
public interface ISectionBoxRepository
{
    /// <summary>The view active in Revit now.</summary>
    Task<ActiveViewInfo> ActiveViewAsync();

    /// <summary>
    /// Reads the current selection (model elements, or rooms and spaces for
    /// <see cref="BoxSourceKind.Rooms"/>); when it holds none and <paramref name="pick"/> is true,
    /// asks the user to pick.
    /// </summary>
    /// <returns>Null when nothing was selected or picked (or the pick was cancelled).</returns>
    Task<BoxSelection?> LoadAsync(BoxSourceKind kind, bool pick);

    /// <summary>Every view a callout can be drawn in (plans, sections, elevations, details), by type then name.</summary>
    Task<IReadOnlyList<CalloutHost>> HostsAsync();

    /// <summary>Makes the views, as one Undo entry, then opens the first one when asked.</summary>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    Task<BoxOutcome> CreateAsync(DocumentKey document, BoxRequest request);
}
