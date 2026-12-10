using AnonGee.Core.Bulk;
using AnonGee.Core.Results;
using AnonGee.Core.Text;
using AnonGee.Revit.Bulk;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Threading;
using Autodesk.Revit.DB;

namespace AnonGee.Features.Essentials.BulkTools;

/// <summary>Revit implementation of <see cref="IBulkTargetRepository"/> over the shared Bulk framework.</summary>
/// <remarks>
/// Collecting, renaming and where-used come from the kind's <see cref="IBulkKindProvider"/>;
/// every change runs through <see cref="BulkBatch"/>, so it is one transaction named
/// "AnonGee · Bulk Delete" in Revit's Undo menu and one refused item never stops the rest.
/// Every call goes through the dispatcher, so it is safe from a modeless window.
/// </remarks>
public sealed class RevitBulkTargetRepository : IBulkTargetRepository
{
    private readonly IRevitDispatcher _revit;
    private readonly IBulkKindRegistry _kinds;

    /// <summary>Creates the repository.</summary>
    public RevitBulkTargetRepository(IRevitDispatcher revit, IBulkKindRegistry kinds)
    {
        _revit = revit ?? throw new ArgumentNullException(nameof(revit));
        _kinds = kinds ?? throw new ArgumentNullException(nameof(kinds));
    }

    /// <inheritdoc />
    public Task<BulkSnapshot> LoadAsync(string kind)
    {
        var provider = _kinds.Provider(kind);
        return _revit.RunAsync(app =>
        {
            var document = app.RequireActiveDocument();
            var items = provider.Collect(document)
                .Where(i => !string.IsNullOrEmpty(i.Name))
                .OrderBy(i => i.Name, NaturalComparer.Instance)
                .ToList();
            return new BulkSnapshot(DocumentKey.Of(document), items);
        });
    }

    /// <inheritdoc />
    public Task<IReadOnlyDictionary<long, ItemImpact>> InspectAsync(string kind, DocumentKey document, IReadOnlyCollection<long> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var provider = _kinds.Provider(kind);
        return _revit.RunAsync<IReadOnlyDictionary<long, ItemImpact>>(app =>
        {
            var doc = app.RequireDocument(document);
            var usedBy = provider.UsageIndex(doc);
            return ids.Distinct().ToDictionary(id => id, id => ImpactInspector.Inspect(doc, id, usedBy));
        });
    }

    /// <inheritdoc />
    public Task<OperationSummary> DeleteAsync(string kind, DocumentKey document, IReadOnlyCollection<long> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var info = _kinds.Provider(kind).Info;
        if (!info.Can(BulkCapabilities.Delete))
        {
            throw new NotSupportedException($"Bulk Delete does not delete {info.Plural}.");
        }

        return _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            return BulkBatch.Run(doc, "Bulk Delete", batch =>
            {
                foreach (var id in ids)
                {
                    var elementId = new ElementId(id);
                    // An earlier delete may already have taken this one with it.
                    if (doc.GetElement(elementId) is null)
                    {
                        batch.Skip($"{info.Noun} {id}", "already deleted with another item");
                        continue;
                    }

                    // Built-in, the active view, the last of its kind: Revit refuses, the rest go ahead.
                    batch.Try($"{info.Noun} {id}", () => doc.Delete(elementId) is { Count: > 0 });
                }
            }).Summary;
        });
    }

    /// <inheritdoc />
    public Task<OperationSummary> RenameAsync(string kind, DocumentKey document, IReadOnlyCollection<RenameStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        var provider = _kinds.Provider(kind);
        return _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            return BulkBatch.Run(doc, "Bulk Rename", batch =>
            {
                foreach (var step in steps)
                {
                    batch.Try($"{step.OldName} → {step.NewName}", () => provider.Rename(doc, step.Id, step.NewName));
                }
            }).Summary;
        });
    }
}
