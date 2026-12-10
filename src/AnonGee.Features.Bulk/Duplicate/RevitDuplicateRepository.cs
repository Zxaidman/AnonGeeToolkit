using AnonGee.Core.Bulk.Duplicate;
using AnonGee.Core.Results;
using AnonGee.Core.Text;
using AnonGee.Features.Bulk.Shared;
using AnonGee.Revit.Bulk;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Threading;
using AnonGee.Revit.Views;
using Autodesk.Revit.DB;

namespace AnonGee.Features.Bulk.Duplicate;

/// <summary>Revit implementation of <see cref="IDuplicateRepository"/>, over <see cref="ViewDuplication"/>.</summary>
public sealed class RevitDuplicateRepository(IRevitDispatcher revit, IBulkKindRegistry kinds) : IDuplicateRepository
{
    private const string Tool = "Bulk Duplicate";
    private readonly IRevitDispatcher _revit = revit ?? throw new ArgumentNullException(nameof(revit));
    private readonly IBulkKindRegistry _kinds = kinds ?? throw new ArgumentNullException(nameof(kinds));

    /// <inheritdoc />
    public Task<DuplicateLoad> LoadAsync(string kind)
    {
        var provider = _kinds.Provider(kind);
        return _revit.RunAsync(app =>
        {
            var doc = app.RequireActiveDocument();
            var items = provider.Collect(doc)
                .OrderBy(i => i.Name, NaturalComparer.Instance)
                .ThenBy(i => i.Detail, NaturalComparer.Instance)
                .ToList();

            // Views, sheets and templates share one name scope in Revit.
            var names = BuiltInKindProviders.Of<View>(doc).Select(v => v.Name).ToList();
            var refusals = new Dictionary<(long, DuplicateMode), string>();
            foreach (var view in BulkReads.Elements(doc, items.Select(i => i.Id)).OfType<View>())
            {
                foreach (var mode in Enum.GetValues<DuplicateMode>())
                {
                    if (ViewDuplication.WhyNot(view, mode) is { } reason)
                    {
                        refusals[(view.Id.Value, mode)] = reason;
                    }
                }
            }

            return new DuplicateLoad(DocumentKey.Of(doc), items, names, refusals);
        });
    }

    /// <inheritdoc />
    public Task<OperationSummary> ApplyAsync(DocumentKey document, DuplicateMode mode, IReadOnlyCollection<DuplicateStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        return _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            return BulkBatch.Run(doc, Tool, batch =>
            {
                foreach (var step in steps)
                {
                    var what = $"{step.SourceName} → {step.NewName}";
                    if (doc.GetElement(new ElementId(step.SourceId)) is not View view)
                    {
                        batch.Skip(what, "view gone");
                        continue;
                    }

                    batch.Try(what, () => ViewDuplication.Duplicate(view, mode, step.NewName) != ElementId.InvalidElementId);
                }
            }).Summary;
        });
    }
}
