using System.Globalization;
using System.IO;
using AnonGee.Core.ColumnWall;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Results;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Failures;
using AnonGee.Revit.Selection;
using AnonGee.Revit.Threading;
using AnonGee.UI.Progress;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace AnonGee.Features.Structural.ConvertColumn;

/// <summary>Revit implementation of <see cref="IColumnWallConversionService"/>; every call goes through the dispatcher.</summary>
/// <remarks>
/// Same shape as Convert Floor: a run is one transaction group, "AnonGee · Convert Column",
/// assimilated into one undo step, with each element in its own transaction so one failure rolls
/// back that element only. Before the group starts, the model file is copied to
/// "AnonGee backups" next to it.
/// </remarks>
public sealed class RevitColumnWallConversionService : IColumnWallConversionService
{
    private const string ToolTitle = ColumnWallConverter.ToolTitle;

    private readonly IRevitDispatcher _revit;
    private readonly IProgressService _progress;

    /// <summary>Creates the service.</summary>
    public RevitColumnWallConversionService(IRevitDispatcher revit, IProgressService progress)
    {
        _revit = revit ?? throw new ArgumentNullException(nameof(revit));
        _progress = progress ?? throw new ArgumentNullException(nameof(progress));
    }

    /// <inheritdoc />
    public Task<ColumnWallSelection?> SelectAsync() =>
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
                    selected = uiDocument.PickElements(e => ColumnWallReader.KindOf(e) is not null || e is Group, "Pick structural columns and walls, then Finish");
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

            // A picked group stands for its members (guided mode works on grouped elements).
            var expanded = selected.SelectMany(e => e is Group g ? g.GetMemberIds().Select(document.GetElement).OfType<Element>() : [e]).ToList();
            var ids = expanded.Where(e => ColumnWallReader.KindOf(e) is not null).Select(e => e.Id.Value).Distinct().ToList();
            return new ColumnWallSelection(DocumentKey.Of(document), ids, expanded.Count - ids.Count);
        });

    /// <inheritdoc />
    public Task<IReadOnlyList<ColumnWallPlan>> PlanAsync(DocumentKey document, IReadOnlyList<long> elementIds, ColumnWallSettings settings)
    {
        ArgumentNullException.ThrowIfNull(elementIds);
        ArgumentNullException.ThrowIfNull(settings);
        return _revit.RunAsync<IReadOnlyList<ColumnWallPlan>>(app =>
        {
            var doc = app.RequireDocument(document);
            return _progress.Run(ToolTitle, scope =>
            {
                var elements = Elements(doc, elementIds).ToList();
                var planner = new PlannerInputs(doc, settings, elements);
                scope.SetTotal(elements.Count);
                var plans = new List<ColumnWallPlan>();
                foreach (var element in elements)
                {
                    plans.Add(planner.PlanSafe(element).Plan);
                    scope.Advance("Analysing columns and walls...");
                }

                return plans;
            }, showAfterItems: 20);
        });
    }

    /// <inheritdoc />
    public Task<ColumnWallOutcome> ConvertAsync(DocumentKey document, IReadOnlyList<long> elementIds, ColumnWallSettings settings)
    {
        ArgumentNullException.ThrowIfNull(elementIds);
        ArgumentNullException.ThrowIfNull(settings);
        return _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            var backup = settings.BackupBeforeRun ? Backup(doc) : "off";
            var run = new ConversionRun(doc, settings);

            // The progress window opens before the transaction group: showing a window pumps the
            // dispatcher, which is best done with no Revit transaction open.
            _progress.Run(ToolTitle, scope =>
            {
                run.Execute(Elements(doc, elementIds).ToList(), scope);
                return true;
            });

            if (run.GuideView is { } view)
            {
                app.ActiveUIDocument.RequestViewChange(view);
            }
            else if (settings.SelectResultsAfterRun && run.NewIds.Count > 0)
            {
                app.ActiveUIDocument.Select(run.NewIds);
            }

            return new ColumnWallOutcome(run.BuildReport(backup), run.Converted, run.Attempted, run.Guided);
        });
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<GroupGuideStatus>> CheckGuidedAsync(DocumentKey document, IReadOnlyList<GroupGuideEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        return _revit.RunAsync<IReadOnlyList<GroupGuideStatus>>(app =>
        {
            var doc = app.RequireDocument(document);
            return entries.Select(entry =>
            {
                var created = doc.GetElement(entry.NewUniqueId);
                return new GroupGuideStatus(
                    entry,
                    OldStillThere: doc.GetElement(entry.OldUniqueId) is not null,
                    NewMissing: created is null,
                    NewInGroup: created is not null && created.GroupId != ElementId.InvalidElementId);
            }).ToList();
        });
    }

    /// <inheritdoc />
    public Task<DocumentKey?> ActiveDocumentAsync() =>
        _revit.RunAsync(app => app.ActiveUIDocument?.Document is { IsFamilyDocument: false } document ? DocumentKey.Of(document) : null);

    /// <inheritdoc />
    public Task SelectGuidedAsync(DocumentKey document, IReadOnlyList<string> uniqueIds) =>
        _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            var ids = uniqueIds.Select(doc.GetElement).OfType<Element>().Select(e => e.Id).ToList();
            app.ActiveUIDocument.Select(ids);
            return ids.Count;
        });

    /// <inheritdoc />
    public Task<bool> DeleteGuideViewAsync(DocumentKey document, string viewUniqueId) =>
        _revit.RunAsync(app =>
        {
            var doc = app.RequireDocument(document);
            if (doc.GetElement(viewUniqueId) is not View view)
            {
                return false;
            }

            if (app.ActiveUIDocument.ActiveView.Id == view.Id)
            {
                throw new InvalidOperationException("Switch to another view first: Revit cannot delete the active view.");
            }

            using var transaction = new Transaction(doc, $"AnonGee · {ToolTitle}: delete guide view");
            transaction.Start();
            doc.Delete(view.Id);
            transaction.Commit();
            return true;
        });

    private static IEnumerable<Element> Elements(Document document, IEnumerable<long> ids) =>
        ids.Select(id => document.GetElement(new ElementId(id))).OfType<Element>().Where(e => ColumnWallReader.KindOf(e) is not null);

    /// <summary>
    /// Copies the model file to "AnonGee backups" beside it and returns where, or why there is
    /// none. Throws when a local file exists but cannot be copied, so nothing is changed without
    /// the backup the user asked for.
    /// </summary>
    private static string Backup(Document document)
    {
        if (document.IsModelInCloud)
        {
            return "skipped: cloud model (use the cloud version history)";
        }

        var path = document.PathName;
        if (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path))
        {
            throw new InvalidOperationException("Save the model once first so a backup copy can be made, or turn off \"Back up the model first\" in Options.");
        }

        var folder = Path.Combine(Path.GetDirectoryName(path)!, "AnonGee backups");
        var target = Path.Combine(folder, string.Create(CultureInfo.InvariantCulture,
            $"{Path.GetFileNameWithoutExtension(path)} before {ToolTitle} {DateTime.Now:yyyyMMdd-HHmmss}{Path.GetExtension(path)}"));
        try
        {
            Directory.CreateDirectory(folder);
            System.IO.File.Copy(path, target, overwrite: false);
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException($"The backup copy could not be saved ({ex.Message}). Nothing was changed.", ex);
        }

        return document.IsModified ? $"{target} (last saved state: changes since the last save are covered by Undo only)" : target;
    }

    /// <summary>What every plan of one run shares: the type lists, read once, and the guided group.</summary>
    private sealed class PlannerInputs(Document document, ColumnWallSettings settings, IReadOnlyList<Element> elements)
    {
        private readonly List<WallTypeInfo> _wallTypes = ColumnWallReader.WallTypes(document);
        private readonly List<ColumnTypeInfo> _columnTypes = ColumnWallReader.ColumnTypes(document, settings);
        private readonly ElementId? _group = settings.GroupMode == GroupMode.Guided ? ColumnWallPlanner.FirstGroup(elements) : null;

        public (ColumnWallPlan Plan, ColumnWallPlanContext? Context) PlanSafe(Element element)
        {
            try
            {
                var context = ColumnWallPlanner.Plan(element, settings, _group, _wallTypes, _columnTypes);
                return (context.Plan, context);
            }
            catch (Exception ex) when (ex is Autodesk.Revit.Exceptions.ApplicationException or InvalidOperationException or InvalidCastException)
            {
                FileLog.Error($"{ToolTitle}: analysis of {element.Id.Value} failed", ex);
                return (ColumnWallPlanner.Failed(element, ex.Message), null);
            }
        }
    }

    /// <summary>One conversion run and what it produced.</summary>
    private sealed class ConversionRun(Document document, ColumnWallSettings settings)
    {
        private readonly List<(ColumnWallPlan Plan, ColumnWallResult Result)> _results = [];
        private readonly List<ColumnWallPlan> _skipped = [];
        private Group? _group;
        private bool _cancelled;

        public List<ElementId> NewIds { get; } = [];

        public List<GroupGuideEntry> Guided { get; } = [];

        public View3D? GuideView { get; private set; }

        public int Converted => _results.Count(r => r.Result.Succeeded);

        public int Attempted => _results.Count;

        private bool IsGuided => settings.GroupMode == GroupMode.Guided;

        public void Execute(List<Element> elements, IProgressScope scope)
        {
            // Plan again: the model may have changed since the window showed its list.
            var planner = new PlannerInputs(document, settings, elements);
            var contexts = new List<ColumnWallPlanContext>();
            foreach (var element in elements)
            {
                var (plan, context) = planner.PlanSafe(element);
                if (context is null || plan.IsBlocked)
                {
                    _skipped.Add(plan);
                }
                else
                {
                    contexts.Add(context);
                }
            }

            _group = contexts.Select(c => c.Group).FirstOrDefault(g => g is not null);
            var origin = (_group?.Location as LocationPoint)?.Point;

            using var transactionGroup = new TransactionGroup(document, $"AnonGee · {ToolTitle}");
            transactionGroup.Start();
            try
            {
                scope.SetTotal(contexts.Count);
                for (var i = 0; i < contexts.Count; i++)
                {
                    if (scope.CancellationToken.IsCancellationRequested)
                    {
                        _cancelled = true;
                        break;
                    }

                    var context = contexts[i];
                    scope.Report(i + 1, "Converting columns and walls...");
                    var result = ConvertOne(context);
                    _results.Add((context.Plan, result));
                    if (result.NewId is { } newId)
                    {
                        NewIds.Add(newId);
                    }
                }

                if (IsGuided && _group is not null && NewIds.Count > 0)
                {
                    MakeGuide(origin);
                }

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

        public RunReport BuildReport(string backup)
        {
            var report = new RunReport(ToolTitle)
            {
                Headline = (IsGuided ? $"Built {Converted} of {Attempted} element(s) over group members; finish in Edit Group." : $"Converted {Converted} of {Attempted} column(s) and wall(s).")
                    + (_cancelled ? " (cancelled)" : string.Empty),
                Outcome = Attempted == 0 ? RunOutcome.NothingToDo : Converted == Attempted ? RunOutcome.Success : Converted == 0 ? RunOutcome.Failed : RunOutcome.Partial,
            };
            report.Fact("Converted", Converted).Fact("Failed", Attempted - Converted).Fact("Backup", backup);
            if (_skipped.Count > 0)
            {
                report.Fact("Skipped", _skipped.Count);
            }

            if (Guided.Count > 0)
            {
                foreach (var line in GroupGuideText.Steps(Guided[0].GroupTypeName, Guided.Count))
                {
                    report.Detail(line);
                }

                report.Detail(GuideView is { } view ? $"  3D view: '{view.Name}' (opened for you)." : "  The 3D view could not be made; isolate the group yourself.");
                report.Detail(string.Empty);
            }

            report.Detail("Old id → new id, type, notes:");
            foreach (var (plan, result) in _results)
            {
                var line = $"  {ColumnWallConverter.Describe(plan.Kind, result)}  '{result.TargetType}'  {(result.Succeeded ? "OK" : "FAILED")}  {string.Join("; ", result.Notes)}  [old UniqueId {result.OldUniqueId}]";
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
                report.Failure($"{plan.Id}  skipped: {string.Join("; ", plan.Blockers)}");
            }

            var losses = _results.Where(r => r.Result.Succeeded && r.Plan.Warnings.Count > 0).ToList();
            if (losses.Count > 0)
            {
                report.Detail(string.Empty).Detail("To check:");
                foreach (var (plan, _) in losses)
                {
                    report.Detail($"  {plan.Id}: {string.Join("; ", plan.Warnings)}");
                }
            }

            return report;
        }

        private ColumnWallResult ConvertOne(ColumnWallPlanContext context)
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

            var oldUniqueId = context.Source.UniqueId;
            transaction.Start();
            try
            {
                var result = ColumnWallConverter.Convert(context, settings, keepSource: IsGuided);
                if (transaction.Commit() != TransactionStatus.Committed)
                {
                    var reason = swallower is { Messages.Count: > 0 } ? swallower.Messages[^1] : "Revit rolled the change back";
                    return new ColumnWallResult(plan.Id, oldUniqueId, null, null, plan.TargetTypeName, [reason]);
                }

                return result;
            }
            catch (Exception ex) when (ex is ColumnWallException or Autodesk.Revit.Exceptions.ApplicationException or InvalidOperationException)
            {
                if (transaction.HasStarted() && !transaction.HasEnded())
                {
                    transaction.RollBack();
                }

                if (ex is not ColumnWallException)
                {
                    FileLog.Error($"{ToolTitle}: element {plan.Id} failed", ex);
                }

                return new ColumnWallResult(plan.Id, oldUniqueId, null, null, plan.TargetTypeName, [ex.Message]);
            }
        }

        /// <summary>The 3D view and the open entries of a guided run; checks the group origin did not move.</summary>
        private void MakeGuide(XYZ? originBefore)
        {
            var group = _group!;
            var done = _results.Where(r => r.Result.Succeeded).ToList();
            using (var transaction = new Transaction(document, "Guide view for Edit Group"))
            {
                transaction.Start();
                var oldIds = done.Select(r => document.GetElement(r.Result.OldUniqueId)?.Id).OfType<ElementId>().ToList();
                GuideView = GroupGuideView.Create(document, group, oldIds, done.Select(r => r.Result.NewId!).ToList());
                if (transaction.Commit() != TransactionStatus.Committed)
                {
                    GuideView = null;
                }
            }

            var originAfter = (document.GetElement(group.Id) as Group)?.Location is LocationPoint p ? p.Point : null;
            if (originBefore is not null && originAfter is not null && originBefore.DistanceTo(originAfter) > 1e-6)
            {
                FileLog.Info($"{ToolTitle}: group {group.Id.Value} origin moved by {originBefore.DistanceTo(originAfter)} ft");
            }

            var typeName = group.GroupType?.Name ?? "?";
            foreach (var (plan, result) in done)
            {
                Guided.Add(new GroupGuideEntry(
                    document.Title,
                    document.PathName ?? string.Empty,
                    typeName,
                    result.OldUniqueId,
                    result.NewUniqueId!,
                    ColumnWallConverter.Describe(plan.Kind, result),
                    GuideView?.UniqueId));
            }
        }
    }
}
