using System.Diagnostics;
using AnonGee.Core.Joins;
using AnonGee.Features.Essentials.Shared;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Hosting;
using AnonGee.Revit.Selection;
using AnonGee.UI.Dialogs;
using AnonGee.UI.Lists;
using AnonGee.UI.Progress;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Essentials.UnjoinByCategory;

/// <summary>
/// Unjoins the selected elements from everything they are joined to in the categories the
/// user ticks. All other joins stay untouched.
/// </summary>
/// <remarks>
/// <para>Ported from <c>Modify.stack/UnjoinByCategory.pushbutton</c>. A one-shot command:
/// select (or pick), tick categories, unjoin, report.</para>
/// <para>
/// Joins are symmetric, so each pair is keyed once (<see cref="ElementPair"/>) and never
/// unjoined twice, even if both sides are selected. There is no <c>AreElementsJoined</c>
/// re-check before unjoining: every pair comes from the scan a moment earlier in the same
/// command, so it is joined by definition, and re-checking would double the API calls.
/// </para>
/// </remarks>
[Transaction(TransactionMode.Manual)]
public sealed class UnjoinByCategoryCommand : AnonGeeCommand
{
    /// <summary>The tool name, as dialogs and the Undo menu show it.</summary>
    public const string Title = "Unjoin by Category";

    /// <summary>Show the progress window only for runs with at least this many pairs.</summary>
    private const int ProgressMinimum = 50;

    /// <inheritdoc />
    protected override string ToolName => Title;

    /// <inheritdoc />
    protected override Result Run(UIApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var document = app.RequireActiveDocument();
        var dialogs = ServiceHost.Provider.GetRequiredService<IDialogService>();
        var progress = ServiceHost.Provider.GetRequiredService<IProgressService>();

        var selected = app.ActiveUIDocument.SelectedOrPick(_ => true, "Select elements to unjoin");
        if (selected.Count == 0)
        {
            return Result.Cancelled;
        }

        // Scan: group every join by the category of the element on the other side.
        var scanClock = Stopwatch.StartNew();
        var scanner = new JoinScanner(document);
        var plan = new UnjoinPlan();
        scanner.Visit(selected, (element, other) =>
            plan.Add(element.Id.Value, other.Id.Value, other.Category?.Id.Value ?? UnjoinPlan.NoCategoryKey, other.Category?.Name ?? string.Empty));
        var scanTime = scanClock.Elapsed;

        if (plan.IsEmpty)
        {
            dialogs.Alert(Title, "Nothing in the selection is joined to anything.");
            return Result.Cancelled;
        }

        var rows = plan.Categories.Select(c => new SelectableItem<long>(c.Key, c.Label)).ToList();
        var chosen = dialogs.Pick(new PickListRequest<long>(Title, "Unjoin the selection from these categories", rows, "Unjoin") { KeepOrder = true });
        if (chosen is not { Count: > 0 })
        {
            return Result.Cancelled;
        }

        var pairs = plan.PairsFor(chosen).ToList();
        var failures = new List<PairFailure>();
        var done = 0;
        IReadOnlyList<string> warnings = [];
        var unjoinClock = Stopwatch.StartNew();
        try
        {
            progress.Run(Title, scope =>
            {
                scope.SetTotal(pairs.Count);
                return document.ChangeQuietly($"AnonGee · {Title}", () =>
                {
                    foreach (var pair in pairs)
                    {
                        scope.CancellationToken.ThrowIfCancellationRequested();
                        if (Unjoin(document, scanner, pair) is { } failure)
                        {
                            failures.Add(failure);
                        }
                        else
                        {
                            done++;
                        }

                        scope.Advance();
                    }

                    return done;
                }, out warnings);
            }, ProgressMinimum);
        }
        catch (OperationCanceledException)
        {
            dialogs.Alert(Title, "Cancelled. Nothing was unjoined.");
            return Result.Cancelled;
        }

        var outcome = new UnjoinOutcome(done, pairs.Count, chosen.Select(plan.NameOf).ToList(), scanTime, unjoinClock.Elapsed, failures, warnings.Count);
        dialogs.ShowReport(outcome.ToReport(Title));
        return Result.Succeeded;
    }

    private static PairFailure? Unjoin(Document document, JoinScanner scanner, ElementPair pair)
    {
        var a = scanner.Get(pair.Low);
        var b = scanner.Get(pair.High);
        if (a is null || b is null)
        {
            return new PairFailure(pair.Low, pair.High, "element no longer exists");
        }

        try
        {
            JoinGeometryUtils.UnjoinGeometry(document, a, b);
            return null;
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            return new PairFailure(pair.Low, pair.High, ex.Message);
        }
    }
}
