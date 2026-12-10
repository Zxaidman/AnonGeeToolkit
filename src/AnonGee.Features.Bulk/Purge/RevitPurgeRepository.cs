using AnonGee.Core.Bulk;
using AnonGee.Core.Bulk.Purge;
using AnonGee.Core.Results;
using AnonGee.Core.Text;
using AnonGee.Features.Bulk.Shared;
using AnonGee.Revit.Bulk;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Threading;
using Autodesk.Revit.DB;

namespace AnonGee.Features.Bulk.Purge;

/// <summary>Revit implementation of <see cref="IPurgeRepository"/>.</summary>
/// <remarks>
/// <para>"Unused" is Revit's own answer, <c>Document.GetUnusedElements</c> (the list behind Purge
/// Unused), narrowed to the kind; filters and templates also count as unused when no view
/// uses them. Views are never in Revit's list: Bulk Purge offers the views placed on no sheet,
/// except the active view, and starts with none ticked.</para>
/// <para>Deep scan repeats delete-and-ask in a sub-transaction that is always rolled back, up to
/// <see cref="MaxPasses"/> passes, so the model is unchanged by a scan.</para>
/// </remarks>
public sealed class RevitPurgeRepository(IRevitDispatcher revit, IBulkKindRegistry kinds) : IPurgeRepository
{
    /// <summary>Most purge passes a deep scan runs; nesting deeper than this is rare.</summary>
    public const int MaxPasses = 5;

    private const string Tool = "Bulk Purge";
    private readonly IRevitDispatcher _revit = revit ?? throw new ArgumentNullException(nameof(revit));
    private readonly IBulkKindRegistry _kinds = kinds ?? throw new ArgumentNullException(nameof(kinds));

    /// <inheritdoc />
    public Task<BulkLoad<PurgeCandidate>> LoadAsync(string kind, bool deep)
    {
        var provider = _kinds.Provider(kind);
        return _revit.RunAsync(app =>
        {
            var doc = app.RequireActiveDocument();
            var items = provider.Collect(doc).ToDictionary(i => i.Id);
            List<PurgeCandidate> candidates;
            if (kind == BulkKinds.Views)
            {
                var active = app.ActiveUIDocument?.ActiveView?.Id.Value;
                var placed = PlacedViews(doc);
                candidates = items.Values
                    .Where(i => i.Id != active && !placed.Contains(i.Id))
                    .Select(i => new PurgeCandidate(i.Id, i.Name, kind, i.Detail))
                    .ToList();
            }
            else
            {
                candidates = Unused(doc, provider, items.Keys).Select(id => Candidate(items[id], kind, 1)).ToList();
                if (deep && candidates.Count > 0)
                {
                    candidates.AddRange(DeepScan(doc, provider, items, kind, candidates));
                }
            }

            var sorted = candidates
                .OrderBy(c => c.Pass)
                .ThenBy(c => c.Name, NaturalComparer.Instance)
                .ToList();
            return new BulkLoad<PurgeCandidate>(DocumentKey.Of(doc), sorted);
        });
    }

    /// <inheritdoc />
    public Task<OperationSummary> ApplyAsync(DocumentKey document, string kind, IReadOnlyCollection<PurgeCandidate> candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        var provider = _kinds.Provider(kind);
        return _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            return BulkBatch.Run(doc, Tool, batch =>
            {
                foreach (var pass in candidates.GroupBy(c => c.Pass).OrderBy(g => g.Key))
                {
                    // Ask again each pass: the earlier passes free the later ones, and the model may
                    // have changed since the scan. Views are checked against sheets instead.
                    var ids = pass.Select(c => c.Id).ToList();
                    var stillFree = kind == BulkKinds.Views
                        ? ids.Except(PlacedViews(doc)).ToHashSet()
                        : Unused(doc, provider, ids);
                    foreach (var candidate in pass)
                    {
                        if (!stillFree.Contains(candidate.Id))
                        {
                            batch.Skip(candidate.Name, "in use now");
                            continue;
                        }

                        batch.Try(candidate.Name, () => doc.Delete(new ElementId(candidate.Id)).Count > 0);
                    }
                }
            }).Summary;
        });
    }

    private static PurgeCandidate Candidate(NamedItem item, string kind, int pass) => new(item.Id, item.Name, kind, item.Detail, pass);

    /// <summary>Of <paramref name="ids"/>, the ones nothing uses now.</summary>
    private static HashSet<long> Unused(Document doc, IBulkKindProvider provider, IEnumerable<long> ids)
    {
        var wanted = ids.ToHashSet();
        var unused = doc.GetUnusedElements(new HashSet<ElementId>())
            .Select(id => id.Value)
            .Where(wanted.Contains)
            .ToHashSet();

        // Revit keeps a filter or template no view uses out of its purge list; Bulk Purge offers them.
        foreach (var (id, uses) in provider.UsageIndex(doc))
        {
            if (uses == 0 && wanted.Contains(id))
            {
                unused.Add(id);
            }
        }

        return unused;
    }

    private static List<PurgeCandidate> DeepScan(
        Document doc, IBulkKindProvider provider, Dictionary<long, NamedItem> items, string kind, IReadOnlyCollection<PurgeCandidate> first)
    {
        var found = new List<PurgeCandidate>();
        var known = first.Select(c => c.Id).ToHashSet();
        var toDelete = known.ToList();
        using var scan = new Transaction(doc, "AnonGee · Bulk Purge scan (rolled back)");
        scan.Start();
        try
        {
            for (var pass = 2; pass <= MaxPasses && toDelete.Count > 0; pass++)
            {
                foreach (var id in toDelete)
                {
                    try
                    {
                        doc.Delete(new ElementId(id));
                    }
                    catch (Autodesk.Revit.Exceptions.ApplicationException)
                    {
                        // Revit refused this one; the next pass simply will not free what it holds.
                    }
                }

                doc.Regenerate();
                var remaining = items.Keys.Where(id => !known.Contains(id) && doc.GetElement(new ElementId(id)) is not null);
                toDelete = Unused(doc, provider, remaining).ToList();
                foreach (var id in toDelete)
                {
                    known.Add(id);
                    found.Add(Candidate(items[id], kind, pass));
                }
            }
        }
        finally
        {
            scan.RollBack(); // A scan never changes the model.
        }

        return found;
    }

    private static HashSet<long> PlacedViews(Document doc)
    {
        var placed = BuiltInKindProviders.Of<Viewport>(doc).Select(v => v.ViewId.Value).ToHashSet();
        foreach (var schedule in BuiltInKindProviders.Of<ScheduleSheetInstance>(doc))
        {
            placed.Add(schedule.ScheduleId.Value);
        }

        // A dependent view's parent is not deleted with the dependent: keep parents with dependents too.
        foreach (var view in BuiltInKindProviders.Of<View>(doc))
        {
            var parent = view.GetPrimaryViewId();
            if (parent != ElementId.InvalidElementId)
            {
                placed.Add(parent.Value);
            }
        }

        return placed;
    }
}
