using AnonGee.Core.Bulk.Numbering;
using AnonGee.Core.Results;
using AnonGee.Core.Text;
using AnonGee.Features.Bulk.Shared;
using AnonGee.Revit.Bulk;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Threading;
using Autodesk.Revit.DB;

namespace AnonGee.Features.Bulk.Renumber;

/// <summary>Revit implementation of <see cref="IRenumberRepository"/>.</summary>
public sealed class RevitRenumberRepository(IRevitDispatcher revit, IBulkKindRegistry kinds) : IRenumberRepository
{
    private const string Tool = "Bulk Renumber";
    private readonly IRevitDispatcher _revit = revit ?? throw new ArgumentNullException(nameof(revit));
    private readonly IBulkKindRegistry _kinds = kinds ?? throw new ArgumentNullException(nameof(kinds));

    /// <inheritdoc />
    public Task<BulkLoad<NumberedItem>> LoadAsync(string kind)
    {
        var provider = _kinds.Provider(kind);
        return _revit.RunAsync(app =>
        {
            var doc = app.RequireActiveDocument();
            var items = BulkReads.Elements(doc, provider.Collect(doc).Select(i => i.Id))
                .Select(e =>
                {
                    var (x, y, _) = NumberField.Position(e);
                    return new NumberedItem(e.Id.Value, NumberField.DisplayName(e), NumberField.Read(e), x, y,
                        NumberField.LevelElevation(e), ElementFactsReader.LevelName(e));
                })
                .OrderBy(i => i.Current, NaturalComparer.Instance)
                .ThenBy(i => i.Name, NaturalComparer.Instance)
                .ToList();
            return new BulkLoad<NumberedItem>(DocumentKey.Of(doc), items);
        });
    }

    /// <inheritdoc />
    public Task<OperationSummary> ApplyAsync(DocumentKey document, string kind, IReadOnlyList<NumberStep> steps, bool twoPhase)
    {
        ArgumentNullException.ThrowIfNull(steps);
        return _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            return BulkBatch.Run(doc, Tool, batch =>
            {
                var moved = new HashSet<long>();
                if (twoPhase)
                {
                    // Phase 1: free every number of the run, so no final number clashes for a moment.
                    foreach (var step in steps)
                    {
                        if (doc.GetElement(new ElementId(step.Id)) is { } element
                            && batch.Try($"{step.OldValue} (temporary)", () => NumberField.Write(element, RenumberPlan.TemporaryValue(step.Id)), count: false))
                        {
                            moved.Add(step.Id);
                        }
                    }
                }

                foreach (var step in steps)
                {
                    var what = $"{step.OldValue} → {step.NewValue}";
                    if (doc.GetElement(new ElementId(step.Id)) is not { } element)
                    {
                        batch.Skip(what, "element gone");
                        continue;
                    }

                    if (twoPhase && !moved.Contains(step.Id))
                    {
                        continue; // Phase 1 already listed why.
                    }

                    if (!batch.Try(what, () => NumberField.Write(element, step.NewValue)) && moved.Contains(step.Id))
                    {
                        // Never leave a temporary number behind: put the old one back.
                        batch.Try($"{step.OldValue} (restore)", () => NumberField.Write(element, step.OldValue), count: false);
                    }
                }
            }).Summary;
        });
    }
}
