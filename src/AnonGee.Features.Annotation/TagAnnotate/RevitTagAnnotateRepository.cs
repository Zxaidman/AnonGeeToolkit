using AnonGee.Core.Annotation;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Geometry2D;
using AnonGee.Core.Geometry3D;
using AnonGee.Core.Results;
using AnonGee.Core.Text;
using AnonGee.Core.Units;
using AnonGee.Revit.Annotation;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Sheets;
using AnonGee.Revit.Geometry;
using AnonGee.Revit.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace AnonGee.Features.Annotation.TagAnnotate;

/// <summary>Revit implementation of <see cref="ITagAnnotateRepository"/>.</summary>
/// <remarks>
/// Every call goes through the dispatcher, so it is safe from the modeless window. Each change
/// is one transaction ("AnonGee · Tag and Annotate · Tag" and so on), so one Ctrl+Z undoes a
/// whole run. Warnings Revit raises while tagging or dimensioning (overlaps, room tag outside
/// its room) never interrupt the run.
/// </remarks>
public sealed class RevitTagAnnotateRepository : ITagAnnotateRepository
{
    private const string Undo = "AnonGee · " + TagAnnotateCommand.Title;

    private readonly IRevitDispatcher _revit;

    /// <summary>Creates the repository.</summary>
    public RevitTagAnnotateRepository(IRevitDispatcher revit) =>
        _revit = revit ?? throw new ArgumentNullException(nameof(revit));

    /// <inheritdoc />
    public Task<ViewSnapshot> LoadAsync() =>
        _revit.RunAsync(app =>
        {
            var document = app.RequireActiveDocument();
            var view = document.ActiveView;
            var key = DocumentKey.Of(document);
            var views = AnnotatableViews(document);
            if (!ViewCapabilities.CanAnnotate(view))
            {
                return ViewSnapshot.NotAnnotatable(key, view?.Id.Value ?? -1, view?.Name ?? "(no view)", views);
            }

            var tagged = ViewTags.TaggedElementIds(document, view);
            var categories = new List<CategoryCoverage>();
            foreach (var group in Taggable(document, view).GroupBy(e => e.Category.BuiltInCategory))
            {
                var pair = TagCategories.For(group.Key)!.Value;
                var types = ViewTags.TypesOf(document, pair.Tag).Select(t => new TagTypeOption(t.Id.Value, t.Name)).ToList();
                var elements = group.ToList();
                categories.Add(new CategoryCoverage(
                    (long)group.Key,
                    elements[0].Category.Name,
                    elements.Count,
                    elements.Count(e => !tagged.Contains(e.Id.Value)),
                    types));
            }

            var selected = Selected(app, document);
            return new ViewSnapshot(
                key,
                view.Id.Value,
                view.Name,
                Math.Max(1, view.Scale),
                CanAnnotate: true,
                categories.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ToList(),
                TagsInView: ViewTags.InView(document, view).Count,
                SelectedTags: selected.Count(e => ViewTags.IsTag(e) && e.OwnerViewId == view.Id),
                Grids: InView<Grid>(document, view).Count,
                Levels: InView<Level>(document, view).Count,
                Walls: InView<Wall>(document, view).Count,
                SelectedElements: selected.Count(IsDimensionable),
                Views: views);
        });

    /// <inheritdoc />
    public Task<OperationSummary> TagAsync(ViewSnapshot view, IReadOnlyList<TagRequest> requests, TagOptions options)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(requests);
        ArgumentNullException.ThrowIfNull(options);
        return _revit.RunAsync(app =>
        {
            var (document, active) = Require(app, view);
            var byCategory = requests.ToDictionary(r => (BuiltInCategory)r.CategoryId, r => new ElementId(r.TagTypeId));
            var tagged = ViewTags.TaggedElementIds(document, active);
            var targets = Taggable(document, active)
                .Where(e => byCategory.ContainsKey(e.Category.BuiltInCategory) && !tagged.Contains(e.Id.Value))
                .ToList();
            if (targets.Count == 0)
            {
                return new OperationSummary(0, 0);
            }

            var plane = ViewGeometry.PlaneOf(active);
            var offset = Length.MmToFeet(TagPlacement.PaperToModelMm(options.OffsetPaperMm, active.Scale));
            var orientation = options.Orientation switch
            {
                TagOrientationChoice.Vertical => TagOrientation.Vertical,
                TagOrientationChoice.Model => TagOrientation.AnyModelDirection,
                _ => TagOrientation.Horizontal,
            };

            return document.ChangeQuietly($"{Undo} · Tag", () =>
            {
                int done = 0, skipped = 0;
                foreach (var element in targets)
                {
                    var category = element.Category.BuiltInCategory;
                    var kind = TagCategories.For(category)!.Value.Kind;
                    var head = HeadFor(element, kind, active, plane, options.Position, offset);
                    var tag = head is null
                        ? null
                        : ViewTags.Place(document, active, element, kind, byCategory[category], head, options.Leader, orientation);
                    if (tag is null)
                    {
                        skipped++;
                    }
                    else
                    {
                        done++;
                    }
                }

                return new OperationSummary(done, skipped);
            }, out _);
        });
    }

    /// <inheritdoc />
    public Task<OperationSummary> ArrangeAsync(ViewSnapshot view, ArrangeOptions options)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(options);
        return _revit.RunAsync(app =>
        {
            var (document, active) = Require(app, view);
            var tags = options.Scope == ArrangeScope.Selected
                ? Selected(app, document).Where(e => ViewTags.IsTag(e) && e.OwnerViewId == active.Id).ToList()
                : ViewTags.InView(document, active);

            var plane = ViewGeometry.PlaneOf(active);
            var footprints = new List<TagFootprint>();
            var byId = new Dictionary<long, Element>();
            foreach (var tag in tags)
            {
                if (tag.get_BoundingBox(active) is { } box)
                {
                    footprints.Add(new TagFootprint(tag.Id.Value, Rect(plane, box)));
                    byId[tag.Id.Value] = tag;
                }
            }

            var gap = Length.MmToFeet(TagPlacement.PaperToModelMm(options.GapPaperMm, active.Scale));
            var moves = TagArranger.Plan(footprints, options.Mode, gap);
            if (moves.Count == 0)
            {
                return new OperationSummary(0, tags.Count - footprints.Count);
            }

            return document.ChangeQuietly($"{Undo} · Arrange", () =>
            {
                var done = moves.Count(m => ViewTags.MoveHead(byId[m.Id], Vector(plane, m.Delta)));
                return new OperationSummary(done, moves.Count - done + (tags.Count - footprints.Count));
            }, out _);
        });
    }

    /// <inheritdoc />
    public Task<OperationSummary> DimensionAsync(ViewSnapshot view, IReadOnlyList<long> viewIds, DimensionOptions options)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(viewIds);
        ArgumentNullException.ThrowIfNull(options);
        return _revit.RunAsync(app =>
        {
            var document = app.RequireDocument(view.Document);
            var selected = options.SelectedElements ? Selected(app, document).Where(IsDimensionable).ToList() : [];
            int done = 0, skipped = 0;
            document.ChangeQuietly($"{Undo} · Dimension", () =>
            {
                foreach (var id in viewIds)
                {
                    if (document.GetElement(new ElementId(id)) is not View target || !ViewCapabilities.CanAnnotate(target))
                    {
                        skipped++;
                        FileLog.Info($"{TagAnnotateCommand.Title}: view {id} is gone or can't hold dimensions");
                        continue;
                    }

                    var (d, s) = DimensionView(document, target, selected, options);
                    done += d;
                    skipped += s;
                }

                return true;
            }, out _);
            return new OperationSummary(done, skipped);
        });
    }

    /// <summary>Everything <paramref name="options"/> asks for in one view; returns placed and skipped counts.</summary>
    private static (int Done, int Skipped) DimensionView(Document document, View view, List<Element> selected, DimensionOptions options)
    {
        var scale = Math.Max(1, view.Scale);
        var strings = new DatumStringOptions(
            Length.MmToFeet(TagPlacement.PaperToModelMm(options.InsetPaperMm, scale)),
            options.BothEnds,
            options.Overall,
            Length.MmToFeet(TagPlacement.PaperToModelMm(options.StringGapPaperMm, scale)));
        var dimensioner = new SelfDimensioner(document, view);
        int done = 0, skipped = 0;

        void Datums(IEnumerable<DatumPlane> datums)
        {
            foreach (var group in dimensioner.GroupParallel(datums))
            {
                if (group.Count < 2)
                {
                    continue; // A lone grid direction has nothing to measure to.
                }

                var (count, note) = dimensioner.DimensionDatums(group, strings);
                done += count;
                if (note is not null)
                {
                    skipped++;
                    FileLog.Info($"{TagAnnotateCommand.Title}: {view.Name}: {note}");
                }
            }
        }

        void Elements(IEnumerable<Element> elements)
        {
            foreach (var element in elements)
            {
                var (count, note) = dimensioner.DimensionElement(element);
                done += count;
                if (count == 0)
                {
                    skipped++;
                    FileLog.Info($"{TagAnnotateCommand.Title}: {view.Name}: element {element.Id.Value}: {note}");
                }
            }
        }

        if (options.Grids)
        {
            Datums(InView<Grid>(document, view));
        }

        if (options.Levels)
        {
            Datums(InView<Level>(document, view));
        }

        var walls = options.WallThickness ? InView<Wall>(document, view) : [];
        Elements(walls);

        if (selected.Count > 0)
        {
            // AutoDIM's rule, limited to what this view shows. Walls already done above are not repeated.
            var shown = Visible(document, view, selected);
            var wallIds = walls.Select(w => w.Id).ToHashSet();
            Datums(shown.OfType<DatumPlane>());
            Elements(shown.Where(e => e is not DatumPlane && !wallIds.Contains(e.Id)));
        }

        return (done, skipped);
    }

    /// <summary>The elements of <paramref name="elements"/> that <paramref name="view"/> shows.</summary>
    private static List<Element> Visible(Document document, View view, List<Element> elements) =>
        new FilteredElementCollector(document, elements.Select(e => e.Id).ToList())
            .WherePasses(new VisibleInViewFilter(document, view.Id))
            .ToElements()
            .ToList();

    /// <summary>Model elements, grids and levels: what AutoDIM's selection rule can dimension.</summary>
    private static bool IsDimensionable(Element element) =>
        element is DatumPlane
        || (element.Category is { CategoryType: CategoryType.Model } && element is not ElementType && !element.ViewSpecific);

    /// <summary>Every non-template view that can hold dimensions, by type then name.</summary>
    private static List<NamedItem> AnnotatableViews(Document document) =>
        new FilteredElementCollector(document).OfClass(typeof(View)).Cast<View>()
            .Where(v => !v.IsTemplate && ViewCapabilities.CanAnnotate(v))
            .Select(v => new NamedItem(v.Id.Value, v.Name, v.TypeLabel()))
            .OrderBy(v => v.Detail, NaturalComparer.Instance)
            .ThenBy(v => v.Name, NaturalComparer.Instance)
            .ToList();

    /// <summary>The snapshot's model and view, or <see cref="ModelChangedException"/> when the user moved on.</summary>
    private static (Document Document, View View) Require(UIApplication app, ViewSnapshot snapshot)
    {
        var document = app.RequireDocument(snapshot.Document);
        var view = document.ActiveView;
        if (!snapshot.CanAnnotate || view is null || view.Id.Value != snapshot.ViewId)
        {
            throw new ModelChangedException(
                "The active view changed since this window read it. It has been refreshed; check it and try again.");
        }

        return (document, view);
    }

    /// <summary>
    /// Elements of every taggable category that the view shows, nested components and unplaced
    /// rooms left out. Room and space tags are placed in plans only, area tags in area plans.
    /// </summary>
    private static IEnumerable<Element> Taggable(Document document, View view)
    {
        var categories = TagCategories.Taggable
            .Where(c => TagCategories.For(c)!.Value.Kind switch
            {
                TagKind.Area => view.ViewType == ViewType.AreaPlan,
                TagKind.Room or TagKind.Space => view is ViewPlan,
                _ => true,
            })
            .ToList();
        return new FilteredElementCollector(document, view.Id)
            .WherePasses(new ElementMulticategoryFilter(categories))
            .WhereElementIsNotElementType()
            .Where(e => e.Category is not null
                        && e is not FamilyInstance { SuperComponent: not null }
                        && e is not SpatialElement { Area: <= 0 });
    }

    private static List<T> InView<T>(Document document, View view)
        where T : Element =>
        new FilteredElementCollector(document, view.Id).OfClass(typeof(T)).Cast<T>().ToList();

    private static List<Element> Selected(UIApplication app, Document document) =>
        app.ActiveUIDocument?.Selection.GetElementIds().Select(document.GetElement).OfType<Element>().ToList() ?? [];

    /// <summary>
    /// Where the new tag's head goes. Room, space and area tags always go on the element's
    /// location point: Revit warns when they sit outside their element.
    /// </summary>
    private static XYZ? HeadFor(Element element, TagKind kind, View view, ViewPlane plane, TagPosition position, double offset)
    {
        if (kind != TagKind.Independent)
        {
            return (element.Location as LocationPoint)?.Point;
        }

        if ((element.get_BoundingBox(view) ?? element.get_BoundingBox(null)) is not { } box)
        {
            return null;
        }

        var depth = plane.Depth(box.Transform.OfPoint(box.Min.Add(box.Max).Multiply(0.5)).ToPoint3());
        var head = TagPlacement.HeadPoint(Rect(plane, box), position, offset);
        return plane.ToModel(head.X, head.Y, depth).ToXyz();
    }

    /// <summary>The rectangle a bounding box covers in the view.</summary>
    private static ViewRectangle Rect(ViewPlane plane, BoundingBoxXYZ box) =>
        plane.Project(box.Corners().Select(c => c.ToPoint3()));

    /// <summary>A shift in view coordinates as a model vector.</summary>
    private static XYZ Vector(ViewPlane plane, Point2 delta) =>
        (plane.ToModel(delta.X, delta.Y) - plane.Origin).ToXyz();
}
