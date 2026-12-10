using AnonGee.Core.Results;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Hosting;
using AnonGee.Revit.Selection;
using AnonGee.UI.Dialogs;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Essentials.AutoDim;

/// <summary>
/// AutoDIM (Self Dimension): dimensions each selected element's own extents in the active view,
/// or chains one dimension across 2+ selected parallel grids or levels.
/// </summary>
/// <remarks>
/// Ported from <c>Action.stack/AutoDIM.pushbutton</c>. When the selection mixes datums and other
/// elements, only the other elements are dimensioned (as in the pyRevit tool). Everything is one
/// transaction.
/// </remarks>
[Transaction(TransactionMode.Manual)]
public sealed class AutoDimCommand : AnonGeeCommand
{
    /// <summary>The tool name, as dialogs and the Undo menu show it.</summary>
    public const string Title = "AutoDIM";

    private static readonly ViewType[] NoDimensionViews =
    [
        ViewType.Schedule, ViewType.DrawingSheet, ViewType.Legend, ViewType.ThreeD,
        ViewType.Walkthrough, ViewType.Rendering, ViewType.Undefined,
    ];

    /// <inheritdoc />
    protected override string ToolName => Title;

    /// <inheritdoc />
    protected override Result Run(UIApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var document = app.RequireActiveDocument();
        var dialogs = ServiceHost.Provider.GetRequiredService<IDialogService>();
        var view = document.ActiveView;
        if (view is null || Array.IndexOf(NoDimensionViews, view.ViewType) >= 0)
        {
            dialogs.Alert(Title, "This view type can't host dimensions.\nOpen a plan, elevation or section and try again.", MessageKind.Warning);
            return Result.Cancelled;
        }

        var selection = app.ActiveUIDocument.SelectedOrPick(_ => true, "Select elements to dimension (or 2+ grids / levels)");
        if (selection.Count == 0)
        {
            dialogs.Alert(Title, "Select an element (or 2+ grids / levels) first.");
            return Result.Cancelled;
        }

        var datums = selection.Where(IsDatum).Cast<DatumPlane>().ToList();
        var solids = selection.Where(e => !IsDatum(e)).ToList();
        var dimensioner = new SelfDimensioner(document, view);
        var report = new RunReport(Title);

        var total = document.Change($"AnonGee · {Title}", () =>
        {
            if (datums.Count > 0 && solids.Count == 0)
            {
                var (count, note) = dimensioner.DimensionDatums(datums);
                if (note is not null)
                {
                    report.Failure(note);
                }

                return count;
            }

            var placed = 0;
            foreach (var element in solids)
            {
                var (count, note) = dimensioner.DimensionElement(element);
                placed += count;
                if (note is not null)
                {
                    report.Failure($"Element {element.Id.Value}: {note}");
                }
            }

            return placed;
        });

        report.Headline = total > 0 ? $"Placed {total} dimension(s)." : "No dimensions placed.";
        if (total == 0)
        {
            report.Outcome = RunOutcome.Failed;
        }

        dialogs.ShowReport(report);
        return Result.Succeeded;
    }

    private static bool IsDatum(Element element) => element is Grid or Level;
}
