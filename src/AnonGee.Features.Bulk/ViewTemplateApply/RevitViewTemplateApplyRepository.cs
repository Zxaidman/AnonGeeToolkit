using AnonGee.Core.Bulk;
using AnonGee.Core.Results;
using AnonGee.Core.Text;
using AnonGee.Features.Bulk.Shared;
using AnonGee.Revit.Bulk;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Threading;
using AnonGee.Revit.Views;
using Autodesk.Revit.DB;

namespace AnonGee.Features.Bulk.ViewTemplateApply;

/// <summary>Revit implementation of <see cref="IViewTemplateApplyRepository"/>.</summary>
/// <remarks>
/// Template checks go through <see cref="ViewTemplateExtensions"/>, shared with Link Manager,
/// so every tool treats "this view's template controls that setting" the same way.
/// </remarks>
public sealed class RevitViewTemplateApplyRepository(IRevitDispatcher revit, IBulkKindRegistry kinds) : IViewTemplateApplyRepository
{
    private const string Tool = "Bulk View Template Apply";

    /// <summary>The template setting that holds a view's filters.</summary>
    private const BuiltInParameter FiltersSetting = BuiltInParameter.VIS_GRAPHICS_FILTERS;

    private readonly IRevitDispatcher _revit = revit ?? throw new ArgumentNullException(nameof(revit));
    private readonly IBulkKindRegistry _kinds = kinds ?? throw new ArgumentNullException(nameof(kinds));

    /// <inheritdoc />
    public Task<AssignLoad> LoadAsync(string kind)
    {
        var targets = _kinds.Provider(kind);
        var views = _kinds.Provider(BulkKinds.Views);
        var filters = kind == BulkKinds.Filters;
        return _revit.RunAsync(app =>
        {
            var doc = app.RequireActiveDocument();
            var items = views.Collect(doc)
                .OrderBy(i => i.Detail, NaturalComparer.Instance)
                .ThenBy(i => i.Name, NaturalComparer.Instance)
                .ToList();
            var targetList = targets.Collect(doc).OrderBy(t => t.Name, NaturalComparer.Instance).ToList();
            var current = new Dictionary<long, AssignCurrent>();
            foreach (var view in BulkReads.Elements(doc, items.Select(i => i.Id)).OfType<View>())
            {
                current[view.Id.Value] = filters ? CurrentFilters(view) : CurrentTemplate(view);
            }

            return new AssignLoad(DocumentKey.Of(doc), items, targetList, current);
        });
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<ElementFacts>> FactsAsync(DocumentKey document, IReadOnlyCollection<long> ids, IReadOnlyCollection<string> parameters) =>
        RevitRuleAssign.FactsAsync(_revit, document, ids, parameters);

    /// <inheritdoc />
    public Task<OperationSummary> ApplyAsync(DocumentKey document, string kind, IReadOnlyCollection<AssignStep> steps, ViewTemplateFix templateFix)
    {
        ArgumentNullException.ThrowIfNull(steps);
        var filters = kind == BulkKinds.Filters;
        return _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            return BulkBatch.Run(doc, Tool, batch =>
            {
                foreach (var step in steps)
                {
                    if (doc.GetElement(new ElementId(step.Id)) is not View view)
                    {
                        batch.Skip($"#{step.Id}", "view gone");
                        continue;
                    }

                    var what = $"{view.Name} → {step.TargetName}";
                    if (filters)
                    {
                        AddFilter(batch, view, new ElementId(step.TargetId), templateFix, what);
                    }
                    else
                    {
                        ApplyTemplate(batch, view, new ElementId(step.TargetId), what);
                    }
                }
            }).Summary;
        });
    }

    private static void ApplyTemplate(BatchScope batch, View view, ElementId template, string what)
    {
        if (!view.IsValidViewTemplate(template))
        {
            batch.Skip(what, "the template is for another view type");
            return;
        }

        batch.Try(what, () =>
        {
            view.ViewTemplateId = template;
            return true;
        });
    }

    private static void AddFilter(BatchScope batch, View view, ElementId filter, ViewTemplateFix fix, string what)
    {
        if (!view.AreGraphicsOverridesAllowed())
        {
            batch.Skip(what, "this view type has no visibility/graphics filters");
            return;
        }

        if (view.TemplateControlling(FiltersSetting) is { } template)
        {
            if (fix == ViewTemplateFix.None)
            {
                batch.Skip(what, $"its template \"{template.Name}\" controls filters");
                return;
            }

            view.ApplyTemplateFix(FiltersSetting, fix);
        }

        batch.Try(what, () =>
        {
            if (!view.IsFilterApplied(filter))
            {
                view.AddFilter(filter);
            }

            return true;
        });
    }

    private static AssignCurrent CurrentTemplate(View view)
    {
        var id = view.ViewTemplateId;
        var name = id != ElementId.InvalidElementId && view.Document.GetElement(id) is View template ? template.Name : "<None>";
        return new AssignCurrent(name, new HashSet<long> { id.Value });
    }

    private static AssignCurrent CurrentFilters(View view)
    {
        if (!view.AreGraphicsOverridesAllowed())
        {
            return new AssignCurrent(string.Empty, new HashSet<long>());
        }

        var ids = view.GetFilters();
        var names = ids.Select(id => view.Document.GetElement(id)?.Name).OfType<string>().Order(NaturalComparer.Instance);
        return new AssignCurrent(string.Join(", ", names), ids.Select(id => id.Value).ToHashSet());
    }
}
