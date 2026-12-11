using AnonGee.Core.Diagnostics;
using AnonGee.Core.Geometry3D;
using AnonGee.Core.SectionBoxes;
using AnonGee.Core.Text;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Elements;
// Revit.Elements (Bulk framework) also has an ElementNames; this file wants the Core.Text one.
using ElementNames = AnonGee.Core.Text.ElementNames;
using AnonGee.Revit.Geometry;
using AnonGee.Revit.Selection;
using AnonGee.Revit.Sheets;
using AnonGee.Revit.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.UI;

namespace AnonGee.Features.Views.SectionBox;

/// <summary>Revit implementation of <see cref="ISectionBoxRepository"/>.</summary>
/// <remarks>
/// Every call goes through the dispatcher, so it is safe from the modeless window. All views of
/// one Create are made in one transaction (one Ctrl+Z); a box Revit refuses is reported and the
/// rest go ahead.
/// </remarks>
public sealed class RevitSectionBoxRepository : ISectionBoxRepository
{
    /// <summary>Name of the Undo entry.</summary>
    public const string TransactionName = "AnonGee · Section and Callout Box";

    private readonly IRevitDispatcher _revit;

    /// <summary>Creates the repository.</summary>
    public RevitSectionBoxRepository(IRevitDispatcher revit) =>
        _revit = revit ?? throw new ArgumentNullException(nameof(revit));

    /// <inheritdoc />
    public Task<ActiveViewInfo> ActiveViewAsync() =>
        _revit.RunAsync(app => Describe(app.RequireActiveDocument().ActiveView));

    /// <inheritdoc />
    public Task<BoxSelection?> LoadAsync(BoxSourceKind kind, bool pick) =>
        _revit.RunAsync(app =>
        {
            var document = app.RequireActiveDocument();
            var uiDocument = app.ActiveUIDocument;
            Func<Element, bool> allow = kind == BoxSourceKind.Rooms ? IsRoom : IsModelElement;
            IReadOnlyList<Element> elements;
            try
            {
                elements = pick
                    ? uiDocument.SelectedOrPick(allow, kind == BoxSourceKind.Rooms ? "Pick rooms or spaces, then Finish" : "Pick elements to fit the box around, then Finish")
                    : uiDocument.SelectedElements(allow);
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException)
            {
                return null; // Esc during the pick.
            }

            if (elements.Count == 0)
            {
                return null;
            }

            var sources = elements.Select(e => ElementExtents.Read(e, Label(e))).ToList();
            return (BoxSelection?)new BoxSelection(DocumentKey.Of(document), kind, sources, ViewNames(document), Describe(document.ActiveView));
        });

    /// <inheritdoc />
    public Task<IReadOnlyList<CalloutHost>> HostsAsync() =>
        _revit.RunAsync(app =>
        {
            var doc = app.RequireActiveDocument();
            return (IReadOnlyList<CalloutHost>)new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>()
                .Where(ViewGeometry.CanHostCallout)
                .Select(v => new CalloutHost(v.Id.Value, v.Name, v.TypeLabel(), CutHeight(doc, v)))
                .OrderBy(h => h.Kind, NaturalComparer.Instance)
                .ThenBy(h => h.Name, NaturalComparer.Instance)
                .ToList();
        });

    /// <inheritdoc />
    public Task<BoxOutcome> CreateAsync(DocumentKey document, BoxRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return _revit.RunAsync(app => Create(app, app.RequireDocument(document), request));
    }

    private static BoxOutcome Create(UIApplication app, Document doc, BoxRequest request)
    {
        var created = new List<string>();
        var failures = new List<string>();
        var names = ViewNames(doc).ToList();
        var active = doc.ActiveView;
        View? first = null;

        doc.Change(TransactionName, () =>
        {
            if (request.Options.Output == BoxOutput.Callout)
            {
                foreach (var callout in request.Callouts ?? [])
                {
                    try
                    {
                        if (doc.GetElement(new ElementId(callout.Host.Id)) is not View parent)
                        {
                            failures.Add($"{callout.Name}: the view {callout.Host.Name} is gone");
                            continue;
                        }

                        var view = MakeCallout(doc, parent, callout.Box.Box);
                        view.Name = ElementNames.Unique(callout.Name, names);
                        names.Add(view.Name);
                        created.Add(view.Name);
                    }
                    catch (Exception ex) when (ex is Autodesk.Revit.Exceptions.ApplicationException or ArgumentException or InvalidOperationException)
                    {
                        FileLog.Error($"Section and Callout Box: {callout.Name} in {callout.Host.Name}", ex);
                        failures.Add($"{callout.Name} in {callout.Host.Name}: {ex.Message}");
                    }
                }

                return;
            }

            foreach (var planned in request.Boxes)
            {
                try
                {
                    View view = request.Options.Output switch
                    {
                        BoxOutput.SectionBox3D => (View)Make3D(doc, active, planned, request.ReuseActive3D && request.Boxes.Count == 1),
                        BoxOutput.Section => ViewSection.CreateSection(doc, TypeOf(doc, ViewFamily.Section), SectionFraming.For(planned.Box, request.Options.Facing, request.Options.Cut).ToBoundingBox()),
                        _ => throw new InvalidOperationException("Callouts are drawn from the request's callout list."),
                    };

                    if (view.Id != active.Id)
                    {
                        view.Name = ElementNames.Unique(planned.Name, names);
                        names.Add(view.Name);
                    }

                    created.Add(view.Name);
                    first ??= view;
                }
                catch (Exception ex) when (ex is Autodesk.Revit.Exceptions.ApplicationException or ArgumentException or InvalidOperationException)
                {
                    FileLog.Error($"Section and Callout Box: {planned.Name}", ex);
                    failures.Add($"{planned.Name}: {ex.Message}");
                }
            }
        });

        // Callouts are drawn in existing views, so there is nothing new to open for them.
        string? opened = null;
        if (request.OpenFirst && first is not null && first.Id != active.Id && request.Options.Output != BoxOutput.Callout)
        {
            app.ActiveUIDocument.RequestViewChange(first);
            opened = first.Name;
        }

        return new BoxOutcome(created, failures, opened);
    }

    private static View3D Make3D(Document doc, View active, PlannedBox planned, bool reuseActive)
    {
        var view = reuseActive && active is View3D { IsTemplate: false } own
            ? own
            : View3D.CreateIsometric(doc, TypeOf(doc, ViewFamily.ThreeDimensional));
        view.IsSectionBoxActive = true;
        view.SetSectionBox(planned.Box.ToSectionBox());
        return view;
    }

    private static View MakeCallout(Document doc, View parent, OrientedBox box)
    {
        if (!ViewGeometry.CanHostCallout(parent))
        {
            throw new InvalidOperationException("Open a plan, section, elevation or detail view to draw a callout in.");
        }

        var plane = ViewGeometry.PlaneOf(parent);
        var rect = plane.Project(box.Corners());
        var p1 = plane.ToModel(rect.MinU, rect.MinV).ToXyz();
        var p2 = plane.ToModel(rect.MaxU, rect.MaxV).ToXyz();
        try
        {
            // A callout of the parent's own type (a plan callout in a plan) is what users expect.
            return ViewSection.CreateCallout(doc, parent.Id, parent.GetTypeId(), p1, p2);
        }
        catch (Autodesk.Revit.Exceptions.ArgumentException)
        {
            // Some parents (elevations, area plans) only take detail callouts.
            return ViewSection.CreateCallout(doc, parent.Id, TypeOf(doc, ViewFamily.Detail), p1, p2);
        }
    }

    /// <summary>A plan's cut height in model Z; null for views that are not plans.</summary>
    private static double? CutHeight(Document doc, View view)
    {
        if (view is not ViewPlan plan)
        {
            return null;
        }

        var range = plan.GetViewRange();
        var level = doc.GetElement(range.GetLevelId(PlanViewPlane.CutPlane)) as Level ?? plan.GenLevel;
        return level is null ? null : level.ProjectElevation + range.GetOffset(PlanViewPlane.CutPlane);
    }

    private static ElementId TypeOf(Document doc, ViewFamily family) =>
        new FilteredElementCollector(doc).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>()
            .Where(t => t.ViewFamily == family)
            .OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(t => t.Id)
            .FirstOrDefault()
        ?? throw new InvalidOperationException($"The model has no {family} view type.");

    private static List<string> ViewNames(Document doc) =>
        new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>().Select(v => v.Name).ToList();

    private static ActiveViewInfo Describe(View view)
    {
        var kind = view switch
        {
            View3D { IsTemplate: false } => ActiveViewKind.ThreeD,
            _ when ViewGeometry.CanHostCallout(view) => ActiveViewKind.CalloutHost,
            _ => ActiveViewKind.Other,
        };
        return new ActiveViewInfo(view.Id.Value, view.Name, kind);
    }

    private static bool IsRoom(Element element) => element is Room { Area: > 0 } or Space { Area: > 0 };

    private static bool IsModelElement(Element element) =>
        element is not ElementType and not View
        && element.Category is { CategoryType: CategoryType.Model }
        && element.ViewSpecific == false;

    private static string Label(Element element)
    {
        if (element is SpatialElement spatial)
        {
            var name = spatial.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString() ?? string.Empty;
            return $"{spatial.Number} {name}".Trim();
        }

        return $"{element.CategoryName()} · {element.Name}";
    }
}
