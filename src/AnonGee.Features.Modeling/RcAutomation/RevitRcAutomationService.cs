using AnonGee.Core.Diagnostics;
using AnonGee.Core.RcAutomation;
using AnonGee.Features.Modeling.Shared.Builders;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using RevitException = Autodesk.Revit.Exceptions.ApplicationException;

namespace AnonGee.Features.Modeling.RcAutomation;

/// <summary>Revit implementation of <see cref="IRcAutomationService"/>.</summary>
/// <remarks>
/// Ported from the RC Automation <c>script.py</c> handler (0.7.0). The whole run is one
/// transaction group, assimilated so Ctrl+Z reverses it at once; inside it, chunks of
/// <see cref="BatchTransactions.DefaultChunkSize"/> hosts each commit or roll back alone, with
/// warnings (not errors) swallowed.
/// </remarks>
public sealed class RevitRcAutomationService : IRcAutomationService
{
    /// <summary>The run's name in Revit's Undo menu.</summary>
    public const string UndoName = "AnonGee · RC Automation";

    private readonly IRevitDispatcher _revit;
    private readonly object _gate = new();
    private PendingPlan? _pending;

    /// <summary>Creates the service.</summary>
    public RevitRcAutomationService(IRevitDispatcher revit) =>
        _revit = revit ?? throw new ArgumentNullException(nameof(revit));

    /// <inheritdoc />
    public Task<RcProbe> ProbeAsync() =>
        _revit.RunAsync(app =>
        {
            var doc = app.RequireActiveDocument();
            var levels = new FilteredElementCollector(doc).OfClass(typeof(Level)).Select(l => l.Name).Order(StringComparer.Ordinal).ToList();
            var barTypes = RebarTypes.BarTypes(doc).Select(t => t.Name).Order(StringComparer.Ordinal).ToList();
            var footings = RebarHosts.HostSummary(doc, RebarHosts.FootingCategory);
            var columns = RebarHosts.HostSummary(doc, RebarHosts.ColumnCategory);
            var marks = RebarHosts.ElementsIn(doc, RebarHosts.FootingCategory)
                .Select(e => e.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString())
                .Where(m => !string.IsNullOrEmpty(m))
                .Select(m => m!)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
                .ToList();
            var firstBar = new FilteredElementCollector(doc).OfClass(typeof(Rebar)).Cast<Rebar>().FirstOrDefault();
            var constraints = firstBar is null ? "no rebar in the model yet to read constraints from" : RebarConstraints.Describe(firstBar);
            var footingElements = RebarHosts.ElementsIn(doc, RebarHosts.FootingCategory);
            var firstFooting = footingElements.Count > 0 ? footingElements[0] : null;
            var cover = firstFooting is null ? "  no footing in the model yet to read cover from" : RebarPlacer.DescribeCover(firstFooting);
            var (present, missing) = IdentityParameters.BoundNames(doc);
            return new RcProbe(doc.Title, levels, barTypes, footings.Total, footings.Hostable, columns.Total, columns.Hostable,
                marks, constraints, cover, present, missing);
        });

    /// <inheritdoc />
    public Task<(DocumentKey Document, RcPlan Plan)> PlanAsync(WorkbookData workbook, RcMode mode, bool replace)
    {
        ArgumentNullException.ThrowIfNull(workbook);
        if (!RcRunText.CanBuild(mode))
        {
            throw new InvalidOperationException(RcRunText.ModeNotBuilt(mode));
        }

        return _revit.RunAsync(app =>
        {
            var doc = app.RequireActiveDocument();
            var key = DocumentKey.Of(doc);
            var (barTypeIds, missing) = FootingRebarRun.ResolveBarTypes(doc, workbook);
            var missingText = missing.Select(m => RcRunText.MissingBarType(m.DiameterMm, m.Name)).ToList();
            PendingPlan pending;
            RcPlan plan;
            if (mode == RcMode.CreateAll)
            {
                var (plans, notes, blockers) = FootingStructureRun.Plan(doc, workbook);
                int bars = 0, elements = 0;
                foreach (var item in plans.Where(p => p.WillCreate))
                {
                    // Counted from the type's own rectangle, as the Python plan did; the run itself
                    // plans each pad from the outline it is built from.
                    if (workbook.FootingType(item.TypeMark) is not { } footing)
                    {
                        continue;
                    }

                    foreach (var layer in RebarSpec.PlanFooting(footing, workbook.FootingRebarFor(item.TypeMark)))
                    {
                        bars += layer.Count;
                        elements += layer.ElementCount;
                    }
                }

                var rows = plans.Select(p => new RcPlanRow(p.Mark, p.TypeMark, "Footing", p.Status, p.Reason, 0, 0, p.LevelName)).ToList();
                plan = new RcPlan(true, rows, bars, elements, missingText, notes, blockers);
                pending = new PendingPlan(key, mode, workbook, [], plans, barTypeIds, replace);
            }
            else
            {
                var hosts = FootingRebarRun.PlanFootings(doc, workbook, replace: replace);
                var creating = hosts.Where(h => h.WillCreate).ToList();
                plan = new RcPlan(false, hosts.Select(h => h.ToRow()).ToList(), creating.Sum(h => h.Bars), creating.Sum(h => h.Elements), missingText, [], []);
                pending = new PendingPlan(key, mode, workbook, hosts, [], barTypeIds, replace);
            }

            lock (_gate)
            {
                _pending = pending;
            }

            return (key, plan);
        });
    }

    /// <inheritdoc />
    public Task<RcRunResult> CreateAsync(DocumentKey document, bool replace, IdentityParameterMode parameters)
    {
        ArgumentNullException.ThrowIfNull(document);
        return _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            PendingPlan? pending;
            lock (_gate)
            {
                pending = _pending;
            }

            if (pending is null || pending.Document != document)
            {
                throw new InvalidOperationException("Nothing to create — plan first.");
            }

            if (doc.IsReadOnly)
            {
                throw new InvalidOperationException("The model is read-only.");
            }

            var result = pending.Mode == RcMode.CreateAll
                ? CreateStructure(doc, pending, parameters)
                : Reinforce(doc, pending, replace, parameters);
            lock (_gate)
            {
                _pending = null;
            }

            return result;
        });
    }

    /// <inheritdoc />
    public void Forget()
    {
        lock (_gate)
        {
            _pending = null;
        }
    }

    /// <summary>
    /// Makes the identity fields writable as far as the user allowed. Creating a shared parameter
    /// changes the project's bindings, so it happens only on an explicit choice and inside the
    /// run's own group: one Ctrl+Z takes the bindings back out with everything else.
    /// </summary>
    private static (bool Write, List<string> Notes) PrepareParameters(Document doc, IdentityParameterMode mode)
    {
        if (mode == IdentityParameterMode.Skip)
        {
            return (false, ["identity parameters: not written, at your request"]);
        }

        var notes = new List<string>();
        var (_, missing) = IdentityParameters.BoundNames(doc);
        if (missing.Count == 0)
        {
            return (true, notes);
        }

        if (mode != IdentityParameterMode.CreateMissingThenFill)
        {
            notes.Add($"this project has no {string.Join(", ", missing)} — those fields are left unfilled. Choose '{IdentityParameters.ModeLabels[1]}' to add them.");
            return (true, notes);
        }

        try
        {
            var (created, parameterNotes) = doc.Change("Add identity shared parameters", () => IdentityParameters.Ensure(doc, missing));
            if (created.Count > 0)
            {
                notes.Add($"created shared parameter(s): {string.Join(", ", created)}");
            }

            notes.AddRange(parameterNotes);
        }
        catch (Exception ex) when (ex is RevitException or InvalidOperationException)
        {
            FileLog.Error("RC Automation: shared parameters could not be created", ex);
            notes.Add($"shared parameters could not be created: {ex.Message}");
        }

        return (true, notes);
    }

    private static RcRunResult Reinforce(Document doc, PendingPlan pending, bool replace, IdentityParameterMode parameters)
    {
        var plans = pending.Hosts.Where(p => p.WillCreate).ToList();
        if (plans.Count == 0)
        {
            throw new InvalidOperationException("Nothing to create — plan first.");
        }

        var view = doc.ActiveView;
        var total = new PlacementResult();
        var notes = new List<string>();
        var done = 0;
        RunGroup(doc, () =>
        {
            var (write, parameterNotes) = PrepareParameters(doc, parameters);
            notes.AddRange(parameterNotes);
            foreach (var (first, last, chunk) in BatchTransactions.Chunks(plans))
            {
                var chunkResult = new PlacementResult();
                var chunkDone = 0;
                var error = BatchTransactions.Chunk(doc, $"Reinforce footings {first}-{last}", () =>
                {
                    foreach (var plan in chunk)
                    {
                        chunkResult.Merge(FootingRebarRun.PlaceFooting(doc, plan, pending.BarTypeIds, view, replace, write));
                        chunkDone++;
                    }
                });
                if (error is null)
                {
                    total.Merge(chunkResult);
                    done += chunkDone;
                }
                else
                {
                    total.Errors.AddRange(chunkResult.Errors);
                    total.Errors.Add($"chunk rolled back: {error}");
                }
            }
        });

        notes.AddRange(total.IdentityNotes);
        return new RcRunResult(false, 0, done, total.Elements, total.Bars, total.Constrained,
            total.ConstraintNotes, total.ConstraintFaces, total.Errors, total.Skipped, notes);
    }

    private static RcRunResult CreateStructure(Document doc, PendingPlan pending, IdentityParameterMode parameters)
    {
        var plans = pending.Footings.Where(p => p.WillCreate).ToList();
        if (plans.Count == 0)
        {
            throw new InvalidOperationException("Nothing to create — plan first.");
        }

        if (FootingBuilder.DefaultTypeId(doc) is not { } baseTypeId)
        {
            throw new InvalidOperationException("This project has no floor type to make a foundation from.");
        }

        var view = doc.ActiveView;
        var typeCache = new Dictionary<long, FloorType>();
        var coverCache = new Dictionary<(CoverFace, long), ElementId>();
        var made = new List<(FootingPlan Item, ElementId Id)>();
        var errors = new List<string>();
        var notes = new List<string>();
        var reinforcement = new PlacementResult();
        RunGroup(doc, () =>
        {
            var (write, parameterNotes) = PrepareParameters(doc, parameters);
            notes.AddRange(parameterNotes);
            foreach (var (first, last, chunk) in BatchTransactions.Chunks(plans))
            {
                var chunkMade = new List<(FootingPlan, ElementId)>();
                var chunkErrors = new List<string>();
                var chunkNotes = new List<string>();
                var error = BatchTransactions.Chunk(doc, $"Create footings {first}-{last}", () =>
                {
                    foreach (var item in chunk)
                    {
                        try
                        {
                            var (element, itemNotes) = FootingStructureRun.CreateOne(doc, item, baseTypeId, typeCache, coverCache, write);
                            chunkMade.Add((item, element.Id));
                            chunkNotes.AddRange(itemNotes);
                        }
                        catch (Exception ex) when (ex is RevitException or InvalidOperationException)
                        {
                            chunkErrors.Add($"{item.Mark}: {ex.Message}");
                        }
                    }
                });

                errors.AddRange(chunkErrors);
                if (error is null)
                {
                    made.AddRange(chunkMade);
                    notes.AddRange(chunkNotes);
                }
                else
                {
                    errors.Add($"chunk rolled back: {error}");

                    // Types and cover types made in a rolled-back chunk are gone; forget them.
                    typeCache.Clear();
                    coverCache.Clear();
                }
            }

            // The pads exist now, so they can host: the same placement Phase 2 runs.
            if (made.Count > 0)
            {
                var result = new PlacementResult();
                var error = BatchTransactions.Chunk(doc, "Reinforce new footings", () =>
                {
                    foreach (var (item, id) in made)
                    {
                        result.Merge(FootingStructureRun.ReinforceNew(doc, pending.Workbook, item, id, pending.BarTypeIds, view, write));
                    }
                });
                if (error is null)
                {
                    reinforcement.Merge(result);
                }
                else
                {
                    errors.Add($"reinforcement rolled back: {error}");
                }
            }
        });

        errors.AddRange(reinforcement.Errors);
        notes.AddRange(reinforcement.IdentityNotes);
        return new RcRunResult(true, made.Count, made.Count, reinforcement.Elements, reinforcement.Bars, reinforcement.Constrained,
            reinforcement.ConstraintNotes, reinforcement.ConstraintFaces, errors, reinforcement.Skipped, notes);
    }

    private static void RunGroup(Document doc, Action work)
    {
        try
        {
            BatchTransactions.InGroup(doc, UndoName, () =>
            {
                work();
                return true;
            });
        }
        catch (Exception ex) when (ex is RevitException or InvalidOperationException)
        {
            FileLog.Error("RC Automation: run rolled back", ex);
            throw new InvalidOperationException($"The run was rolled back: {ex.Message}", ex);
        }
    }

    private sealed record PendingPlan(
        DocumentKey Document,
        RcMode Mode,
        WorkbookData Workbook,
        IReadOnlyList<HostPlan> Hosts,
        IReadOnlyList<FootingPlan> Footings,
        IReadOnlyDictionary<(double?, string), ElementId> BarTypeIds,
        bool Replace);
}
