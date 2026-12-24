using AnonGee.Core.Diagnostics;
using AnonGee.Core.Results;
using AnonGee.Core.Slabs;
using AnonGee.Core.Text;
using AnonGee.Features.Structural.Slabs;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Failures;
using AnonGee.Revit.Selection;
using AnonGee.Revit.Threading;
using AnonGee.UI.Progress;
using Autodesk.Revit.DB;

namespace AnonGee.Features.Structural.ConvertFloor;

/// <summary>Revit implementation of <see cref="ISlabConversionService"/>; every call goes through the dispatcher.</summary>
/// <remarks>
/// Ported from Convert Slab 1.4.1 <c>main</c>. A run is one transaction group,
/// "AnonGee · Convert Floor", assimilated into one undo step, with three phases: ungroup every
/// affected group, convert each slab in its own transaction, regroup. The regroup phase runs even
/// if the user cancelled or slabs failed: leaving the model ungrouped would be worse than a
/// partial conversion.
/// </remarks>
public sealed class RevitSlabConversionService : ISlabConversionService
{
    private const string ToolTitle = "Convert Floor";

    private readonly IRevitDispatcher _revit;
    private readonly IProgressService _progress;

    /// <summary>Creates the service.</summary>
    public RevitSlabConversionService(IRevitDispatcher revit, IProgressService progress)
    {
        _revit = revit ?? throw new ArgumentNullException(nameof(revit));
        _progress = progress ?? throw new ArgumentNullException(nameof(progress));
    }

    /// <inheritdoc />
    public Task<SlabSelection?> SelectAsync() =>
        _revit.RunAsync(app =>
        {
            var uiDocument = app.ActiveUIDocument ?? throw new InvalidOperationException("Open a model first.");
            var document = uiDocument.Document;
            if (document.IsFamilyDocument)
            {
                throw new InvalidOperationException("Run this in a project document.");
            }

            var selected = uiDocument.SelectedElements();
            if (selected.Count == 0)
            {
                try
                {
                    selected = uiDocument.PickElements(e => SlabCategories.KindOf(e) is not null, "Pick structural floors / foundation slabs, then Finish");
                }
                catch (Autodesk.Revit.Exceptions.OperationCanceledException)
                {
                    return null;
                }
            }

            if (selected.Count == 0)
            {
                return null;
            }

            var slabs = selected.Where(e => SlabCategories.KindOf(e) is not null).Select(e => e.Id.Value).Distinct().ToList();
            return new SlabSelection(DocumentKey.Of(document), slabs, selected.Count - slabs.Count);
        });

    /// <inheritdoc />
    public Task<IReadOnlyList<SlabConversionPlan>> PlanAsync(DocumentKey document, IReadOnlyList<long> slabIds, SlabConvertSettings settings)
    {
        ArgumentNullException.ThrowIfNull(slabIds);
        ArgumentNullException.ThrowIfNull(settings);
        return _revit.RunAsync<IReadOnlyList<SlabConversionPlan>>(app =>
        {
            var doc = app.RequireDocument(document);
            return _progress.Run(ToolTitle, scope =>
            {
                scope.SetTotal(slabIds.Count);
                var plans = new List<SlabConversionPlan>();
                foreach (var floor in Slabs(doc, slabIds))
                {
                    plans.Add(PlanSafe(floor, settings).Plan);
                    scope.Advance("Analysing slabs...");
                }

                return plans;
            }, showAfterItems: 20);
        });
    }

    /// <inheritdoc />
    public Task<ConversionOutcome> ConvertAsync(DocumentKey document, IReadOnlyList<long> slabIds, SlabConvertSettings settings)
    {
        ArgumentNullException.ThrowIfNull(slabIds);
        ArgumentNullException.ThrowIfNull(settings);
        return _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            var run = new ConversionRun(doc, settings);

            // The progress window opens before the transaction group: showing a window pumps the
            // dispatcher, which is best done with no Revit transaction open.
            _progress.Run(ToolTitle, scope =>
            {
                run.Execute(Slabs(doc, slabIds).ToList(), scope);
                return true;
            });

            if (settings.SelectResultsAfterRun && run.NewIds.Count > 0)
            {
                app.ActiveUIDocument.Select(run.NewIds);
            }

            return new ConversionOutcome(run.BuildReport(), run.Converted, run.Attempted);
        });
    }

    private static IEnumerable<Floor> Slabs(Document document, IEnumerable<long> ids) =>
        ids.Select(id => document.GetElement(new ElementId(id))).OfType<Floor>().Where(f => SlabCategories.KindOf(f) is not null);

    private static (SlabConversionPlan Plan, SlabPlanContext? Context) PlanSafe(Floor floor, SlabConvertSettings settings)
    {
        try
        {
            var context = SlabPlanner.Plan(floor, settings);
            return (context.Plan, context);
        }
        catch (Exception ex) when (ex is Autodesk.Revit.Exceptions.ApplicationException or InvalidOperationException or InvalidCastException)
        {
            FileLog.Error($"{ToolTitle}: analysis of {floor.Id.Value} failed", ex);
            return (SlabPlanner.Failed(floor, ex.Message), null);
        }
    }

    /// <summary>One conversion run: the three phases and what each produced.</summary>
    private sealed class ConversionRun(Document document, SlabConvertSettings settings)
    {
        private readonly List<(SlabConversionPlan Plan, SlabConversionResult Result)> _results = [];
        private readonly List<SlabConversionPlan> _skipped = [];
        private readonly List<GroupRecord> _groups = [];
        private readonly List<(GroupRecord Group, string Why)> _groupFailures = [];
        private bool _cancelled;

        public List<ElementId> NewIds { get; } = [];

        public int Converted => _results.Count(r => r.Result.Succeeded);

        public int Attempted => _results.Count;

        public void Execute(List<Floor> floors, IProgressScope scope)
        {
            // Plan again: the model may have changed since the window showed its list.
            var contexts = new List<SlabPlanContext>();
            foreach (var floor in floors)
            {
                var (plan, context) = PlanSafe(floor, settings);
                if (context is null || plan.IsBlocked)
                {
                    _skipped.Add(plan);
                }
                else
                {
                    contexts.Add(context);
                }
            }

            // Several slabs can share one group: ungroup it once.
            foreach (var group in contexts.Select(c => c.Group).OfType<Group>().DistinctBy(g => g.Id.Value))
            {
                _groups.Add(GroupRecord.Of(group));
            }

            using var transactionGroup = new TransactionGroup(document, $"AnonGee · {ToolTitle}");
            transactionGroup.Start();
            try
            {
                Ungroup(contexts, scope);
                Convert(contexts, scope);
                Regroup(scope);
                transactionGroup.Assimilate();
            }
            catch
            {
                if (transactionGroup.HasStarted() && !transactionGroup.HasEnded())
                {
                    transactionGroup.RollBack();
                }

                throw;
            }
        }

        public RunReport BuildReport()
        {
            var report = new RunReport(ToolTitle)
            {
                Headline = $"Converted {Converted} of {Plural.Of(Attempted, "slab")}{(_cancelled ? " (cancelled)" : string.Empty)}.",
                Outcome = Attempted == 0 ? RunOutcome.NothingToDo : Converted == Attempted ? RunOutcome.Success : Converted == 0 ? RunOutcome.Failed : RunOutcome.Partial,
            };
            report.Fact("Converted", Converted).Fact("Failed", Attempted - Converted);
            if (_skipped.Count > 0)
            {
                report.Fact("Blocked when re-checked", _skipped.Count);
            }

            foreach (var (plan, result) in _results)
            {
                var line = $"{SlabConverter.Describe(result)}  '{result.TargetType}'  {(result.Succeeded ? "OK" : "FAILED")}  {(result.Delta.Length > 0 ? result.Delta : "-")}  {string.Join("; ", result.Notes)}";
                if (result.Succeeded)
                {
                    report.Detail(line);
                }
                else
                {
                    report.Failure(line);
                }
            }

            foreach (var plan in _skipped)
            {
                report.Failure($"{plan.Id}  blocked: {string.Join("; ", plan.Blockers)}");
            }

            if (_groups.Count > 0 || _groupFailures.Count > 0)
            {
                report.Detail(string.Empty).Detail("Groups:");
                foreach (var group in _groups)
                {
                    var rebuilt = group.Regrouped is { } id ? $"rebuilt as {id.Value}" : "NOT REBUILT";
                    report.Detail($"  '{group.TypeName}'  {Plural.Of(group.Members.Count, "member")}  {rebuilt}  {string.Join("; ", group.Notes)}");
                }

                foreach (var (group, why) in _groupFailures.Where(f => f.Group.Regrouped is null))
                {
                    report.Failure($"Group '{group.TypeName}': {why}");
                }
            }

            var losses = _results.Where(r => r.Result.Succeeded && r.Plan.Warnings.Count > 0).ToList();
            if (losses.Count > 0)
            {
                report.Detail(string.Empty).Detail("Accepted losses:");
                foreach (var (plan, _) in losses)
                {
                    report.Detail($"  {plan.Id}: {string.Join("; ", plan.Warnings)}");
                }
            }

            return report;
        }

        private void Ungroup(List<SlabPlanContext> contexts, IProgressScope scope)
        {
            if (_groups.Count == 0)
            {
                return;
            }

            scope.Report(0, $"Ungrouping {Plural.Of(_groups.Count, "group")}...");
            var failed = new HashSet<long>();
            InTransaction("Ungroup for conversion", () =>
            {
                foreach (var group in _groups)
                {
                    if (group.Ungroup(document) is { } why)
                    {
                        _groupFailures.Add((group, $"ungroup failed: {why}"));
                        failed.Add(group.Id.Value);
                    }
                }
            });

            // A slab whose group would not open must not be converted: it is still grouped, and
            // Floor.Create would fail anyway.
            _groups.RemoveAll(g => failed.Contains(g.Id.Value));
            contexts.RemoveAll(c => c.GroupId is { } id && failed.Contains(id));
        }

        private void Convert(List<SlabPlanContext> contexts, IProgressScope scope)
        {
            scope.SetTotal(contexts.Count);
            var replacements = new Dictionary<long, ElementId>();
            for (var i = 0; i < contexts.Count; i++)
            {
                if (scope.CancellationToken.IsCancellationRequested)
                {
                    _cancelled = true;
                    break;
                }

                var context = contexts[i];
                scope.Report(i + 1, "Converting slabs...");
                var result = ConvertOne(context);
                _results.Add((context.Plan, result));
                if (result.NewId is { } newId)
                {
                    NewIds.Add(newId);
                    replacements[context.Plan.Id] = newId;
                }
            }

            _replacements = replacements;
        }

        private Dictionary<long, ElementId> _replacements = [];

        private void Regroup(IProgressScope scope)
        {
            if (_groups.Count == 0)
            {
                return;
            }

            scope.Report(0, $"Rebuilding {Plural.Of(_groups.Count, "group")}...");
            InTransaction("Regroup after conversion", () =>
            {
                foreach (var group in _groups)
                {
                    if (!group.Regroup(document, _replacements))
                    {
                        _groupFailures.Add((group, group.Notes.Count > 0 ? string.Join("; ", group.Notes) : "unknown"));
                    }
                }
            });
        }

        private SlabConversionResult ConvertOne(SlabPlanContext context)
        {
            var plan = context.Plan;
            using var transaction = new Transaction(document, $"Convert {plan.Id}");
            var swallower = settings.SwallowWarnings ? new WarningSwallower() : null;
            if (swallower is not null)
            {
                var options = transaction.GetFailureHandlingOptions();
                options.SetFailuresPreprocessor(swallower);
                options.SetClearAfterRollback(true);
                transaction.SetFailureHandlingOptions(options);
            }

            transaction.Start();
            try
            {
                var result = SlabConverter.Convert(context);
                if (transaction.Commit() != TransactionStatus.Committed)
                {
                    var reason = swallower is { Messages.Count: > 0 } ? swallower.Messages[^1] : "Revit rolled the change back";
                    return new SlabConversionResult(plan.Id, null, plan.TargetTypeName, string.Empty, [reason]);
                }

                return result;
            }
            catch (Exception ex) when (ex is SlabConversionException or Autodesk.Revit.Exceptions.ApplicationException or InvalidOperationException)
            {
                if (transaction.HasStarted() && !transaction.HasEnded())
                {
                    transaction.RollBack();
                }

                if (ex is not SlabConversionException)
                {
                    FileLog.Error($"{ToolTitle}: slab {plan.Id} failed", ex);
                }

                return new SlabConversionResult(plan.Id, null, plan.TargetTypeName, string.Empty, [ex.Message]);
            }
        }

        private void InTransaction(string name, Action work)
        {
            using var transaction = new Transaction(document, name);
            if (settings.SwallowWarnings)
            {
                var options = transaction.GetFailureHandlingOptions();
                options.SetFailuresPreprocessor(new WarningSwallower());
                options.SetClearAfterRollback(true);
                transaction.SetFailureHandlingOptions(options);
            }

            transaction.Start();
            try
            {
                work();
                transaction.Commit();
            }
            catch
            {
                if (transaction.HasStarted() && !transaction.HasEnded())
                {
                    transaction.RollBack();
                }

                throw;
            }
        }
    }
}
