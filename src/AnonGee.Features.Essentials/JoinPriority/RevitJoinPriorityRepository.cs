using System.Diagnostics;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Joins;
using AnonGee.Features.Essentials.Shared;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Selection;
using AnonGee.Revit.Threading;
using AnonGee.UI.Progress;
using Autodesk.Revit.DB;

namespace AnonGee.Features.Essentials.JoinPriority;

/// <summary>Revit implementation of <see cref="IJoinPriorityRepository"/>.</summary>
/// <remarks>
/// Ported from <c>Modify.stack/JoinPriority.pushbutton</c> (1.2.0). Every call goes through the
/// dispatcher, so it is safe from the modeless window. Same-category joins are left untouched.
/// </remarks>
public sealed class RevitJoinPriorityRepository : IJoinPriorityRepository
{
    /// <summary>Name of the Undo entry.</summary>
    public const string TransactionName = "AnonGee · Join Priority";

    /// <summary>Show the progress window only for runs with at least this many steps.</summary>
    private const int ProgressMinimum = 50;

    private readonly IRevitDispatcher _revit;
    private readonly IProgressService _progress;

    /// <summary>Creates the repository.</summary>
    public RevitJoinPriorityRepository(IRevitDispatcher revit, IProgressService progress)
    {
        _revit = revit ?? throw new ArgumentNullException(nameof(revit));
        _progress = progress ?? throw new ArgumentNullException(nameof(progress));
    }

    /// <inheritdoc />
    public Task<JoinSelection?> LoadAsync(IReadOnlyList<long>? elementIds) =>
        _revit.RunAsync(app =>
        {
            var document = app.RequireActiveDocument();
            IReadOnlyList<Element> elements;
            if (elementIds is null)
            {
                try
                {
                    elements = app.ActiveUIDocument.SelectedOrPick(_ => true, "Select elements for join priority");
                }
                catch (Autodesk.Revit.Exceptions.OperationCanceledException)
                {
                    return null; // Esc during the pick.
                }
            }
            else
            {
                elements = Resolve(document, elementIds);
            }

            if (elements.Count == 0)
            {
                return null;
            }

            var clock = Stopwatch.StartNew();
            var pairs = new JoinScanner(document).DistinctPairs(elements);
            var categories = elements.Concat(pairs.Values.Select(p => p.B))
                .Select(CategoryName)
                .OfType<string>()
                .Distinct(StringComparer.Ordinal)
                .ToList();
            return (JoinSelection?)new JoinSelection(DocumentKey.Of(document), elements.Select(e => e.Id.Value).ToList(), categories, pairs.Count, clock.Elapsed);
        });

    /// <inheritdoc />
    public Task<OverlapScan> DetectOverlapsAsync(DocumentKey document, IReadOnlyList<long> elementIds)
    {
        ArgumentNullException.ThrowIfNull(elementIds);
        return _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            var clock = Stopwatch.StartNew();
            var elements = Resolve(doc, elementIds);
            var existing = new JoinScanner(doc).DistinctPairs(elements);
            var (candidates, categories) = DetectOverlaps(doc, elements, existing.Keys.ToHashSet());
            return new OverlapScan(candidates.Select(c => c.Key).ToList(), categories, clock.Elapsed);
        });
    }

    /// <inheritdoc />
    public Task<JoinPriorityOutcome> ApplyAsync(DocumentKey document, IReadOnlyList<long> elementIds, JoinPriorityRequest request)
    {
        ArgumentNullException.ThrowIfNull(elementIds);
        ArgumentNullException.ThrowIfNull(request);
        return _revit.RunAsync(app => Apply(app.RequireDocument(document), elementIds, request));
    }

    private JoinPriorityOutcome Apply(Document doc, IReadOnlyList<long> elementIds, JoinPriorityRequest request)
    {
        var outcome = new JoinPriorityOutcome { AutoJoin = request.AutoJoin, Refresh = request.RefreshEdges };

        // Re-read the joins now: the model may have changed since the window loaded.
        var clock = Stopwatch.StartNew();
        var scanner = new JoinScanner(doc);
        var elements = Resolve(doc, elementIds);
        var pairs = scanner.DistinctPairs(elements);
        outcome.Scan = clock.Elapsed;

        var refreshPairs = new List<(Element A, Element B)>();
        if (request.RefreshEdges)
        {
            clock.Restart();
            refreshPairs.AddRange(pairs.Values.Where(p => !Overlaps(doc, p.A, p.B)));
            outcome.Check = clock.Elapsed;
            outcome.RefreshCandidates = refreshPairs.Count;
        }

        var orderPairs = new List<(Element A, Element B)>();
        foreach (var (a, b) in pairs.Values)
        {
            var na = CategoryName(a);
            var nb = CategoryName(b);
            if (na is null || nb is null)
            {
                outcome.Unranked++;
            }
            else if (na == nb)
            {
                outcome.SameCategory++;
            }
            else
            {
                orderPairs.Add((a, b));
            }
        }

        // Pairs joined since the overlap search are joined already: nothing to do for them.
        var candidates = new List<(Element A, Element B)>();
        foreach (var key in request.JoinCandidates.Where(c => !pairs.ContainsKey(c)))
        {
            if (scanner.Get(key.Low) is { } a && scanner.Get(key.High) is { } b)
            {
                candidates.Add((a, b));
            }
            else
            {
                outcome.Failures.Add(new PairFailure(key.Low, key.High, "element no longer exists"));
            }
        }

        outcome.JoinCandidates = candidates.Count;
        var ranks = JoinPriorityOrder.Ranks(request.Order);
        var total = (refreshPairs.Count * 2) + (candidates.Count * 2) + orderPairs.Count;

        clock.Restart();
        _progress.Run("Join Priority", scope =>
        {
            scope.SetTotal(total);
            return doc.ChangeAsOne(TransactionName, () =>
            {
                // The refresh needs a real regeneration BETWEEN unjoin and rejoin (that is what
                // fixes the stale dashed linework), so the unjoin commits in its own transaction
                // and the rejoin and priority pass run in a second one. The group makes both
                // one Undo entry.
                var toRejoin = new List<(Element A, Element B)>();
                var lost = new HashSet<ElementPair>();
                IReadOnlyList<string> unjoinWarnings = [];
                if (refreshPairs.Count > 0)
                {
                    doc.ChangeQuietly("Unjoin (refresh)", () =>
                    {
                        foreach (var (a, b) in refreshPairs)
                        {
                            Step(scope);
                            if (Try(() => JoinGeometryUtils.UnjoinGeometry(doc, a, b)) is { } error)
                            {
                                outcome.Failures.Add(Failure(a, b, $"refresh unjoin failed: {error}"));
                            }
                            else
                            {
                                toRejoin.Add((a, b));
                            }
                        }

                        return toRejoin.Count;
                    }, out unjoinWarnings);
                }

                // Warnings ("joined but do not intersect"...) are dismissed so the commit runs straight through.
                doc.ChangeQuietly("Join Priority", () =>
                {
                    foreach (var (a, b) in toRejoin)
                    {
                        Step(scope);
                        if (Try(() => JoinGeometryUtils.JoinGeometry(doc, a, b)) is { } error)
                        {
                            lost.Add(Key(a, b));
                            outcome.Failures.Add(Failure(a, b, $"REJOIN FAILED, join lost: {error}"));
                        }
                        else
                        {
                            outcome.Refreshed++;
                        }
                    }

                    foreach (var (a, b) in candidates)
                    {
                        Step(scope);
                        if (Try(() => JoinGeometryUtils.JoinGeometry(doc, a, b)) is { } error)
                        {
                            outcome.Failures.Add(Failure(a, b, error));
                            continue;
                        }

                        outcome.Joined++;
                        if (CategoryName(a) != CategoryName(b))
                        {
                            orderPairs.Add((a, b));
                        }
                        else
                        {
                            outcome.SameCategory++;
                        }
                    }

                    foreach (var (a, b) in orderPairs)
                    {
                        Step(scope);
                        if (lost.Contains(Key(a, b)))
                        {
                            continue;
                        }

                        Order(doc, ranks, a, b, outcome);
                    }

                    return outcome;
                }, out var warnings);
                outcome.Warnings = unjoinWarnings.Count + warnings.Count;
                return outcome;
            });
        }, ProgressMinimum);
        outcome.Apply = clock.Elapsed;
        return outcome;
    }

    /// <summary>Makes the higher-priority element the cutting one.</summary>
    private static void Order(Document doc, IReadOnlyDictionary<string, int> ranks, Element a, Element b, JoinPriorityOutcome outcome)
    {
        var side = JoinPriorityOrder.Cutter(ranks, CategoryName(a) ?? string.Empty, CategoryName(b) ?? string.Empty);
        if (side is null)
        {
            outcome.Failures.Add(Failure(a, b, "category is not in the priority list"));
            return;
        }

        var (cutter, cut) = side == CutSide.FirstCuts ? (a, b) : (b, a);
        try
        {
            if (JoinGeometryUtils.IsCuttingElementInJoin(doc, cutter, cut))
            {
                outcome.AlreadyCorrect++;
            }
            else
            {
                JoinGeometryUtils.SwitchJoinOrder(doc, cutter, cut);
                outcome.Switched++;
            }
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            outcome.Failures.Add(Failure(a, b, ex.Message));
        }
    }

    /// <summary>
    /// Selected elements against the WHOLE model: overlapping pairs that are not joined yet.
    /// Works with a single selected element.
    /// </summary>
    private static (List<(ElementPair Key, Element A, Element B)> Candidates, List<string> Categories) DetectOverlaps(
        Document doc, IReadOnlyList<Element> elements, HashSet<ElementPair> existing)
    {
        var seen = new HashSet<ElementPair>();
        var candidates = new List<(ElementPair, Element, Element)>();
        var categories = new HashSet<string>(StringComparer.Ordinal);
        foreach (var element in elements)
        {
            if (CategoryName(element) is null || element.get_BoundingBox(null) is not { } box)
            {
                continue;
            }

            IList<Element> hits;
            try
            {
                hits = new FilteredElementCollector(doc)
                    .WhereElementIsNotElementType()
                    .WherePasses(new BoundingBoxIntersectsFilter(new Outline(box.Min, box.Max)))
                    .WherePasses(new ElementIntersectsElementFilter(element))
                    .ToElements();
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException ex)
            {
                // No solid geometry to test against.
                FileLog.Info($"Join Priority: overlap search skipped {element.Id.Value}: {ex.Message}");
                continue;
            }

            foreach (var other in hits)
            {
                if (other.Id == element.Id || other.Category is not { CategoryType: CategoryType.Model } category)
                {
                    continue;
                }

                var key = Key(element, other);
                if (existing.Contains(key) || !seen.Add(key))
                {
                    continue;
                }

                categories.Add(category.Name);
                candidates.Add((key, element, other));
            }
        }

        return (candidates, categories.Order(StringComparer.Ordinal).ToList());
    }

    /// <summary>True if the two solids really intersect (not just touch at an edge or face).</summary>
    private static bool Overlaps(Document doc, Element a, Element b)
    {
        try
        {
            return new FilteredElementCollector(doc, new List<ElementId> { b.Id })
                .WherePasses(new ElementIntersectsElementFilter(a))
                .GetElementCount() > 0;
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            // Cannot test: treat as overlapping, so it is not refreshed.
            FileLog.Info($"Join Priority: overlap test {a.Id.Value} / {b.Id.Value} failed: {ex.Message}");
            return true;
        }
    }

    private static List<Element> Resolve(Document doc, IEnumerable<long> ids) =>
        ids.Select(id => doc.GetElement(new ElementId(id))).OfType<Element>().ToList();

    private static string? CategoryName(Element element) =>
        element.Category?.Name is { Length: > 0 } name ? name : null;

    private static ElementPair Key(Element a, Element b) => new(a.Id.Value, b.Id.Value);

    private static PairFailure Failure(Element a, Element b, string reason) => new(a.Id.Value, b.Id.Value, reason);

    private static void Step(IProgressScope scope)
    {
        scope.CancellationToken.ThrowIfCancellationRequested();
        scope.Advance();
    }

    /// <summary>Runs one join call; returns Revit's message when it refuses.</summary>
    private static string? Try(Action action)
    {
        try
        {
            action();
            return null;
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            return ex.Message;
        }
    }
}
