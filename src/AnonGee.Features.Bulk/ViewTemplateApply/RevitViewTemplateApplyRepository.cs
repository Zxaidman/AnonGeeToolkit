using AnonGee.Core.Bulk;
using AnonGee.Core.Results;
using AnonGee.Core.Text;
using AnonGee.Features.Bulk.Shared;
using AnonGee.Revit.Bulk;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Threading;
using Autodesk.Revit.DB;

namespace AnonGee.Features.Bulk.ViewTemplateApply;

/// <summary>Revit implementation of <see cref="IViewTemplateApplyRepository"/>.</summary>
public sealed class RevitViewTemplateApplyRepository(IRevitDispatcher revit, IBulkKindRegistry kinds) : IViewTemplateApplyRepository
{
    private const string Tool = "Bulk View Template Apply";

    private readonly IRevitDispatcher _revit = revit ?? throw new ArgumentNullException(nameof(revit));
    private readonly IBulkKindRegistry _kinds = kinds ?? throw new ArgumentNullException(nameof(kinds));

    /// <inheritdoc />
    public Task<AssignLoad> LoadAsync(string kind)
    {
        var targets = _kinds.Provider(kind);
        var views = _kinds.Provider(BulkKinds.Views);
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
                current[view.Id.Value] = CurrentTemplate(view);
            }

            return new AssignLoad(DocumentKey.Of(doc), items, targetList, current);
        });
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<ElementFacts>> FactsAsync(DocumentKey document, IReadOnlyCollection<long> ids, IReadOnlyCollection<string> parameters) =>
        RevitRuleAssign.FactsAsync(_revit, document, ids, parameters);

    /// <inheritdoc />
    public Task<OperationSummary> ApplyAsync(DocumentKey document, IReadOnlyCollection<AssignStep> steps)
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

                    ApplyTemplate(batch, view, new ElementId(step.TargetId), $"{view.Name} → {step.TargetName}");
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

    private static AssignCurrent CurrentTemplate(View view)
    {
        var id = view.ViewTemplateId;
        var name = id != ElementId.InvalidElementId && view.Document.GetElement(id) is View template ? template.Name : "<None>";
        return new AssignCurrent(name, new HashSet<long> { id.Value });
    }
}
