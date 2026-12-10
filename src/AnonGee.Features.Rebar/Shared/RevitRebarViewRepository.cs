using AnonGee.Core.Diagnostics;
using AnonGee.Core.Text;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Elements;
using AnonGee.Revit.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;

namespace AnonGee.Features.Rebar.Shared;

/// <summary>Revit implementation of <see cref="IRebarViewRepository"/>.</summary>
/// <remarks>
/// Ported from the Copy Rebar Visibility and Obscured Rebar pushbuttons. Every call goes
/// through the dispatcher, so it is safe from a modeless window.
/// <para>
/// The pyRevit tools also set "View as Solid" in 3D views. Revit 2023 removed that setting and
/// its API (<c>SetSolidInView</c>): rebar now shows solid in any 3D view at Fine detail, which is
/// why Obscured Rebar still sets 3D views to Fine. The pyRevit code skipped the call on current
/// Revit versions, so dropping it changes nothing.
/// </para>
/// </remarks>
public sealed class RevitRebarViewRepository : IRebarViewRepository
{
    // Views a rebar can be shown or hidden in; drafting views, schedules and sheets do not apply.
    private static readonly Dictionary<ViewType, string> ViewTypeLabels = new()
    {
        [ViewType.ThreeD] = "3D",
        [ViewType.EngineeringPlan] = "Structural Plan",
        [ViewType.FloorPlan] = "Floor Plan",
        [ViewType.CeilingPlan] = "Ceiling Plan",
        [ViewType.Section] = "Section",
        [ViewType.Elevation] = "Elevation",
    };

    private readonly IRevitDispatcher _revit;

    /// <summary>Creates the repository.</summary>
    public RevitRebarViewRepository(IRevitDispatcher revit) =>
        _revit = revit ?? throw new ArgumentNullException(nameof(revit));

    /// <inheritdoc />
    public Task<RebarViewSnapshot> LoadAsync(bool preferSelection) =>
        _revit.RunAsync(app =>
        {
            var doc = app.RequireActiveDocument();
            var views = new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>()
                .Where(v => !v.IsTemplate && ViewTypeLabels.ContainsKey(v.ViewType))
                .Select(v => new RebarViewItem(v.Id.Value, v.Name, ViewTypeLabels[v.ViewType], v is View3D, v.ViewTemplateId != ElementId.InvalidElementId))
                .OrderBy(v => v.Name, NaturalComparer.Instance)
                .ToList();

            List<long>? selected = null;
            if (preferSelection && app.ActiveUIDocument is { } uiDoc)
            {
                var ids = uiDoc.Selection.GetElementIds()
                    .Select(doc.GetElement)
                    .Where(IsRebar)
                    .Select(e => e.Id.Value)
                    .ToList();
                selected = ids.Count > 0 ? ids : null;
            }

            var count = selected?.Count ?? AllRebar(doc).Count;
            return new RebarViewSnapshot(DocumentKey.Of(doc), views, doc.ActiveView?.Id.Value ?? -1, count, selected);
        });

    /// <inheritdoc />
    public Task<CopyVisibilityResult> CopyVisibilityAsync(DocumentKey document, long sourceViewId, IReadOnlyCollection<long> targetViewIds)
    {
        ArgumentNullException.ThrowIfNull(targetViewIds);
        return _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            var source = doc.GetElement(new ElementId(sourceViewId)) as View
                ?? throw new InvalidOperationException("The source view no longer exists. Reload the list.");
            var targets = targetViewIds.Where(id => id != sourceViewId)
                .Select(id => doc.GetElement(new ElementId(id)) as View)
                .OfType<View>()
                .ToList();
            var rebars = AllRebar(doc);

            return doc.Change("AnonGee · Copy Rebar Visibility", () =>
            {
                int hidden = 0, unhidden = 0, unobscured = 0, failed = 0;
                foreach (var target in targets)
                {
                    var toHide = new List<ElementId>();
                    var toUnhide = new List<ElementId>();
                    foreach (var rebar in rebars)
                    {
                        // Hidden state and Unobscured are tried separately: one refused does not skip the other.
                        try
                        {
                            // Only elements Revit allows hiding in the target view.
                            var hiddenInSource = rebar.IsHidden(source);
                            if (hiddenInSource != rebar.IsHidden(target) && rebar.CanBeHidden(target))
                            {
                                (hiddenInSource ? toHide : toUnhide).Add(rebar.Id);
                            }
                        }
                        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
                        {
                            failed++;
                            FileLog.Info($"Copy Rebar Visibility: hidden state of rebar {rebar.Id.Value} in '{target.Name}' skipped: {ex.Message}");
                        }

                        try
                        {
                            if (IsUnobscured(rebar, source) is { } wanted && IsUnobscured(rebar, target) != wanted)
                            {
                                SetUnobscured(rebar, target, wanted);
                                unobscured++;
                            }
                        }
                        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
                        {
                            failed++;
                            FileLog.Info($"Copy Rebar Visibility: Unobscured of rebar {rebar.Id.Value} in '{target.Name}' skipped: {ex.Message}");
                        }
                    }

                    hidden += Apply(target, toHide, hide: true, ref failed);
                    unhidden += Apply(target, toUnhide, hide: false, ref failed);
                }

                return new CopyVisibilityResult(targets.Count, hidden, unhidden, unobscured, failed);
            });
        });
    }

    /// <inheritdoc />
    public Task<UnobscureResult> MakeUnobscuredAsync(DocumentKey document, IReadOnlyCollection<long>? rebarIds, IReadOnlyCollection<long> viewIds)
    {
        ArgumentNullException.ThrowIfNull(viewIds);
        return _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            var rebars = rebarIds is null
                ? AllRebar(doc)
                : rebarIds.Select(id => doc.GetElement(new ElementId(id))).Where(IsRebar).ToList();
            var views = viewIds.Select(id => doc.GetElement(new ElementId(id)) as View).OfType<View>().ToList();

            return doc.Change("AnonGee · Obscured Rebar", () =>
            {
                int changed = 0, detail = 0, templates = 0, failed = 0;
                foreach (var view in views)
                {
                    // A template owns the detail level; changing it here would fail or be undone.
                    if (view.ViewTemplateId != ElementId.InvalidElementId)
                    {
                        templates++;
                    }
                    else
                    {
                        var wanted = view is View3D ? ViewDetailLevel.Fine : ViewDetailLevel.Medium;
                        if (view.DetailLevel != wanted)
                        {
                            try
                            {
                                view.DetailLevel = wanted;
                                detail++;
                            }
                            catch (Autodesk.Revit.Exceptions.ApplicationException ex)
                            {
                                failed++;
                                FileLog.Info($"Obscured Rebar: detail level of '{view.Name}' unchanged: {ex.Message}");
                            }
                        }
                    }

                    foreach (var rebar in rebars)
                    {
                        try
                        {
                            if (IsUnobscured(rebar, view) == false)
                            {
                                SetUnobscured(rebar, view, true);
                                changed++;
                            }
                        }
                        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
                        {
                            failed++;
                            FileLog.Info($"Obscured Rebar: rebar {rebar.Id.Value} in '{view.Name}' skipped: {ex.Message}");
                        }
                    }
                }

                return new UnobscureResult(views.Count, rebars.Count, changed, detail, templates, failed);
            });
        });
    }

    private static bool IsRebar(Element? element) =>
        element is not null && element.BuiltInCategoryOf() == BuiltInCategory.OST_Rebar;

    private static List<Element> AllRebar(Document doc) =>
        new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Rebar).WhereElementIsNotElementType().ToList();

    /// <summary>The element's Unobscured setting in <paramref name="view"/>, or null when it has none.</summary>
    private static bool? IsUnobscured(Element element, View view) => element switch
    {
        Autodesk.Revit.DB.Structure.Rebar r => r.IsUnobscuredInView(view),
        RebarInSystem r => r.IsUnobscuredInView(view),
        RebarContainer r => r.IsUnobscuredInView(view),
        _ => null,
    };

    private static void SetUnobscured(Element element, View view, bool value)
    {
        switch (element)
        {
            case Autodesk.Revit.DB.Structure.Rebar r:
                r.SetUnobscuredInView(view, value);
                break;
            case RebarInSystem r:
                r.SetUnobscuredInView(view, value);
                break;
            case RebarContainer r:
                r.SetUnobscuredInView(view, value);
                break;
        }
    }

    private static int Apply(View view, List<ElementId> ids, bool hide, ref int failed)
    {
        if (ids.Count == 0)
        {
            return 0;
        }

        try
        {
            if (hide)
            {
                view.HideElements(ids);
            }
            else
            {
                view.UnhideElements(ids);
            }

            return ids.Count;
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            failed += ids.Count;
            FileLog.Info($"Copy Rebar Visibility: {(hide ? "hide" : "unhide")} of {ids.Count} rebar in '{view.Name}' refused: {ex.Message}");
            return 0;
        }
    }
}
