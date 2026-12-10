using AnonGee.Core.Bulk;
using AnonGee.Core.Results;
using AnonGee.Core.Text;
using AnonGee.Features.Bulk.Shared;
using AnonGee.Revit.Bulk;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Threading;
using Autodesk.Revit.DB;

namespace AnonGee.Features.Bulk.WorksetAssign;

/// <summary>Revit implementation of <see cref="IWorksetAssignRepository"/>.</summary>
/// <remarks>
/// The workset is the element's "Workset" parameter (ELEM_PARTITION_PARAM), the same one the
/// Properties palette edits; Revit makes it read-only where the workset is fixed (hosted
/// elements follow their host, elements in groups follow the group).
/// </remarks>
public sealed class RevitWorksetAssignRepository(IRevitDispatcher revit, IBulkKindRegistry kinds) : IWorksetAssignRepository
{
    private const string Tool = "Bulk Workset Assign";
    private readonly IRevitDispatcher _revit = revit ?? throw new ArgumentNullException(nameof(revit));
    private readonly IBulkKindRegistry _kinds = kinds ?? throw new ArgumentNullException(nameof(kinds));

    /// <inheritdoc />
    public Task<AssignLoad> LoadAsync(string kind)
    {
        var provider = _kinds.Provider(kind);
        return _revit.RunAsync(app =>
        {
            var doc = app.RequireActiveDocument();
            if (!doc.IsWorkshared)
            {
                throw new InvalidOperationException("This model is not workshared, so it has no worksets to assign.");
            }

            var worksets = new FilteredWorksetCollector(doc).OfKind(WorksetKind.UserWorkset).ToList();
            var names = worksets.ToDictionary(w => w.Id.IntegerValue, w => w.Name);
            var items = provider.Collect(doc)
                .OrderBy(i => i.Name, NaturalComparer.Instance)
                .ThenBy(i => i.Detail, NaturalComparer.Instance)
                .ToList();
            var current = new Dictionary<long, AssignCurrent>();
            foreach (var element in BulkReads.Elements(doc, items.Select(i => i.Id)))
            {
                var id = element.WorksetId.IntegerValue;
                current[element.Id.Value] = new AssignCurrent(names.GetValueOrDefault(id, string.Empty), new HashSet<long> { id });
            }

            var targets = worksets
                .OrderBy(w => w.Name, NaturalComparer.Instance)
                .Select(w => new NamedItem(w.Id.IntegerValue, w.Name))
                .ToList();
            return new AssignLoad(DocumentKey.Of(doc), items, targets, current);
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
                    var what = $"#{step.Id} → {step.TargetName}";
                    if (doc.GetElement(new ElementId(step.Id)) is not { } element)
                    {
                        batch.Skip(what, "element gone");
                        continue;
                    }

                    if (WorksharingUtils.GetCheckoutStatus(doc, element.Id) == CheckoutStatus.OwnedByOtherUser)
                    {
                        batch.Skip(what, "borrowed by another user");
                        continue;
                    }

                    var parameter = element.get_Parameter(BuiltInParameter.ELEM_PARTITION_PARAM);
                    if (parameter is null || parameter.IsReadOnly)
                    {
                        batch.Skip(what, "Revit fixes this element's workset (hosted, grouped or a system element)");
                        continue;
                    }

                    batch.Try(what, () => parameter.Set(checked((int)step.TargetId)));
                }
            }).Summary;
        });
    }
}
