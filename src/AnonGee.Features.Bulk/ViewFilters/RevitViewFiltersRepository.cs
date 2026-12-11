using AnonGee.Core.Bulk.Filters;
using AnonGee.Core.Results;
using AnonGee.Core.Text;
using AnonGee.Revit.Bulk;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Threading;
using AnonGee.Revit.Views;
using Autodesk.Revit.DB;

namespace AnonGee.Features.Bulk.ViewFilters;

/// <summary>Revit implementation of <see cref="IViewFiltersRepository"/>.</summary>
/// <remarks>
/// Views whose type has no Visibility/Graphics filters (schedules, legends...) are left out of the
/// list. Template checks go through <see cref="ViewTemplateExtensions"/>, shared with View
/// Template Apply and Link Manager.
/// </remarks>
public sealed class RevitViewFiltersRepository(IRevitDispatcher revit, IBulkKindRegistry kinds) : IViewFiltersRepository
{
    /// <summary>The Undo name's tool part.</summary>
    public const string Tool = "Bulk View Filters";

    /// <summary>The template setting that holds a view's filters.</summary>
    private const BuiltInParameter FiltersSetting = BuiltInParameter.VIS_GRAPHICS_FILTERS;

    private readonly IRevitDispatcher _revit = revit ?? throw new ArgumentNullException(nameof(revit));
    private readonly IBulkKindRegistry _kinds = kinds ?? throw new ArgumentNullException(nameof(kinds));

    /// <inheritdoc />
    public Task<ViewFiltersLoad> LoadAsync(string kind)
    {
        var provider = _kinds.Provider(kind);
        return _revit.RunAsync(app =>
        {
            var doc = app.RequireActiveDocument();
            var items = new List<NamedItem>();
            var holders = new Dictionary<long, FilterHolder>();
            foreach (var item in provider.Collect(doc))
            {
                if (doc.GetElement(new ElementId(item.Id)) is not View view || !view.AreGraphicsOverridesAllowed())
                {
                    continue;
                }

                items.Add(item);
                holders[item.Id] = new FilterHolder(
                    item.Id,
                    view.GetFilters().Select(f => f.Value).ToList(),
                    view.IsTemplate ? null : view.TemplateControlling(FiltersSetting)?.Name);
            }

            var filters = new FilteredElementCollector(doc).OfClass(typeof(FilterElement))
                .Select(f => new NamedItem(f.Id.Value, f.Name, f is SelectionFilterElement ? "Selection" : "Rule"))
                .OrderBy(f => f.Name, NaturalComparer.Instance)
                .ToList();
            var ordered = items
                .OrderBy(i => i.Detail, NaturalComparer.Instance)
                .ThenBy(i => i.Name, NaturalComparer.Instance)
                .ToList();
            return new ViewFiltersLoad(DocumentKey.Of(doc), ordered, filters, holders);
        });
    }

    /// <inheritdoc />
    public Task<OperationSummary> ApplyAsync(DocumentKey document, IReadOnlyCollection<FilterSetStep> steps, ViewTemplateFix templateFix)
    {
        ArgumentNullException.ThrowIfNull(steps);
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

                    if (!view.IsTemplate && view.TemplateControlling(FiltersSetting) is { } template)
                    {
                        if (templateFix == ViewTemplateFix.None)
                        {
                            batch.Skip(view.Name, $"its template \"{template.Name}\" controls filters");
                            continue;
                        }

                        view.ApplyTemplateFix(FiltersSetting, templateFix);
                    }

                    batch.Try(view.Name, () =>
                    {
                        foreach (var id in step.Add.Select(i => new ElementId(i)).Where(i => !view.IsFilterApplied(i)))
                        {
                            view.AddFilter(id);
                        }

                        foreach (var id in step.Remove.Select(i => new ElementId(i)).Where(view.IsFilterApplied))
                        {
                            view.RemoveFilter(id);
                        }

                        return true;
                    });
                }
            }).Summary;
        });
    }
}
