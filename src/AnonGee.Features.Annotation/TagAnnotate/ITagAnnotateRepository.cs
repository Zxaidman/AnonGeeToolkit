using AnonGee.Core.Annotation;
using AnonGee.Core.Results;
using AnonGee.Core.Text;
using AnonGee.Revit.Documents;

namespace AnonGee.Features.Annotation.TagAnnotate;

/// <summary>A tag type the user can pick, as "Family : Type".</summary>
/// <param name="Id">Element id of the tag type.</param>
/// <param name="Name">"Door Tag : Standard".</param>
public sealed record TagTypeOption(long Id, string Name)
{
    /// <inheritdoc />
    public override string ToString() => Name;
}

/// <summary>How well one category is tagged in the active view.</summary>
/// <param name="CategoryId">The element category (a <c>BuiltInCategory</c> value).</param>
/// <param name="Name">The category's display name.</param>
/// <param name="Total">Elements of the category visible in the view.</param>
/// <param name="Untagged">Of those, how many have no tag in the view.</param>
/// <param name="TagTypes">Loaded tag types for the category, Revit's default first. Empty: no tag family is loaded.</param>
public sealed record CategoryCoverage(long CategoryId, string Name, int Total, int Untagged, IReadOnlyList<TagTypeOption> TagTypes);

/// <summary>What the active view holds that Tag and Annotate works on. Plain data only.</summary>
/// <param name="Document">The model the snapshot came from.</param>
/// <param name="ViewId">The active view.</param>
/// <param name="ViewName">Its name.</param>
/// <param name="Scale">Its scale denominator (100 for 1:100).</param>
/// <param name="CanAnnotate">False for schedules, sheets, 3D views and other views that can't hold tags or dimensions.</param>
/// <param name="Categories">Taggable categories that have elements in the view.</param>
/// <param name="TagsInView">Tags in the view.</param>
/// <param name="SelectedTags">Tags in the current selection.</param>
/// <param name="Grids">Grids visible in the view.</param>
/// <param name="Levels">Levels visible in the view.</param>
/// <param name="Walls">Walls visible in the view.</param>
/// <param name="SelectedElements">Model elements, grids and levels in the current selection (what Dimension's "Selected elements" works on).</param>
/// <param name="Views">Every view that can hold dimensions, for the Dimension tab's view list; detail is the view type.</param>
public sealed record ViewSnapshot(
    DocumentKey Document,
    long ViewId,
    string ViewName,
    int Scale,
    bool CanAnnotate,
    IReadOnlyList<CategoryCoverage> Categories,
    int TagsInView,
    int SelectedTags,
    int Grids,
    int Levels,
    int Walls,
    int SelectedElements,
    IReadOnlyList<NamedItem> Views)
{
    /// <summary>The snapshot for a view that can't be annotated; the Dimension tab can still work on other views.</summary>
    public static ViewSnapshot NotAnnotatable(DocumentKey document, long viewId, string viewName, IReadOnlyList<NamedItem> views) =>
        new(document, viewId, viewName, 1, false, [], 0, 0, 0, 0, 0, 0, views);
}

/// <summary>Tag one category's untagged elements with one tag type.</summary>
/// <param name="CategoryId">The element category.</param>
/// <param name="TagTypeId">The tag type to use.</param>
public sealed record TagRequest(long CategoryId, long TagTypeId);

/// <summary>Which way independent tags read.</summary>
public enum TagOrientationChoice
{
    /// <summary>Horizontal text.</summary>
    Horizontal,

    /// <summary>Vertical text.</summary>
    Vertical,

    /// <summary>Follows the element's direction.</summary>
    Model,
}

/// <summary>How new tags are placed.</summary>
/// <param name="Position">Side of the element.</param>
/// <param name="OffsetPaperMm">Gap from the element, in printed millimetres.</param>
/// <param name="Leader">Draw leaders.</param>
/// <param name="Orientation">Text direction of independent tags.</param>
public sealed record TagOptions(TagPosition Position, double OffsetPaperMm, bool Leader, TagOrientationChoice Orientation);

/// <summary>Which tags Arrange works on.</summary>
public enum ArrangeScope
{
    /// <summary>The tags selected in Revit.</summary>
    Selected,

    /// <summary>Every tag in the active view.</summary>
    AllInView,
}

/// <summary>How tags are arranged.</summary>
/// <param name="Mode">Align, distribute or stack.</param>
/// <param name="Scope">Which tags.</param>
/// <param name="GapPaperMm">Gap between stacked tags, in printed millimetres.</param>
public sealed record ArrangeOptions(ArrangeMode Mode, ArrangeScope Scope, double GapPaperMm);

/// <summary>Which dimensions are placed.</summary>
/// <param name="Grids">Strings across each set of parallel grids.</param>
/// <param name="Levels">Strings across the levels (sections and elevations).</param>
/// <param name="BothEnds">Strings at both ends of the grids or levels.</param>
/// <param name="Overall">An overall string outside each chain of 3+.</param>
/// <param name="InsetPaperMm">How far in from the datum ends the chain sits, in printed mm.</param>
/// <param name="StringGapPaperMm">Gap between chain and overall string, in printed mm.</param>
/// <param name="WallThickness">Dimension the thickness of every wall each view shows.</param>
/// <param name="SelectedElements">
/// AutoDIM's rule for the Revit selection: each selected element's own extents, and one string
/// across each set of 2+ parallel selected grids or levels. In each view, only what it shows.
/// </param>
public sealed record DimensionOptions(
    bool Grids,
    bool Levels,
    bool BothEnds,
    bool Overall,
    double InsetPaperMm,
    double StringGapPaperMm,
    bool WallThickness,
    bool SelectedElements)
{
    /// <summary>True when at least one kind of dimension is asked for.</summary>
    public bool Any => Grids || Levels || WallThickness || SelectedElements;
}

/// <summary>
/// Model access for Tag and Annotate. Every call runs through the Revit dispatcher, so the
/// window can stay open; every change is one named transaction (one Ctrl+Z).
/// </summary>
public interface ITagAnnotateRepository
{
    /// <summary>Reads the active view.</summary>
    Task<ViewSnapshot> LoadAsync();

    /// <summary>Tags every untagged element of the requested categories in the snapshot's view.</summary>
    /// <exception cref="ModelChangedException">The active model or view is no longer the snapshot's.</exception>
    Task<OperationSummary> TagAsync(ViewSnapshot view, IReadOnlyList<TagRequest> requests, TagOptions options);

    /// <summary>Aligns, distributes or stacks tags in the snapshot's view.</summary>
    /// <exception cref="ModelChangedException">The active model or view is no longer the snapshot's.</exception>
    Task<OperationSummary> ArrangeAsync(ViewSnapshot view, ArrangeOptions options);

    /// <summary>
    /// Places the requested dimensions in each of <paramref name="viewIds"/>, in one transaction
    /// (one Undo). Printed sizes are scaled by each view's own scale. Reads the selection when it runs.
    /// </summary>
    /// <exception cref="ModelChangedException">The active model is no longer the snapshot's.</exception>
    Task<OperationSummary> DimensionAsync(ViewSnapshot view, IReadOnlyList<long> viewIds, DimensionOptions options);
}
