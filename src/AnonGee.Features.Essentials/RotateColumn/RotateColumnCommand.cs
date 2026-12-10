using System.Globalization;
using AnonGee.Core.Columns;
using AnonGee.Core.Results;
using AnonGee.Core.Units;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Elements;
using AnonGee.Revit.Hosting;
using AnonGee.Revit.Selection;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Essentials.RotateColumn;

/// <summary>
/// Rotates the selected columns one after another by a growing angle: with n columns, the
/// k-th (sorted by Y, then X) turns k × 360°/n about its own vertical axis.
/// </summary>
/// <remarks>
/// <para>Ported from <c>Action.stack/Rotate Column.pushbutton</c>. The rules are in
/// <see cref="SequentialRotation"/>.</para>
/// <para>Architectural and structural column instances only. A slanted column turns about
/// the vertical through the middle of its location curve. A column Revit refuses to rotate
/// (pinned, in a group, constrained) is reported and the rest go ahead, in one transaction.</para>
/// </remarks>
[Transaction(TransactionMode.Manual)]
public sealed class RotateColumnCommand : AnonGeeCommand
{
    /// <summary>The tool name, as dialogs and the Undo menu show it.</summary>
    public const string Title = "Rotate Column";

    /// <inheritdoc />
    protected override string ToolName => Title;

    /// <inheritdoc />
    protected override Result Run(UIApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var document = app.RequireActiveDocument();
        var dialogs = ServiceHost.Provider.GetRequiredService<IDialogService>();

        var columns = app.ActiveUIDocument
            .SelectedOrPick(IsColumn, "Select the columns to rotate")
            .Cast<FamilyInstance>()
            .ToList();
        if (columns.Count == 0)
        {
            dialogs.Alert(Title, "No columns in the selection. Select architectural or structural columns and try again.");
            return Result.Cancelled;
        }

        var plan = SequentialRotation.Plan(columns, c => LocationOf(c) is { } p ? (p.X, p.Y) : null);
        var report = new RunReport(Title);
        var rotated = document.Change($"AnonGee · {Title}", () =>
        {
            var count = 0;
            foreach (var step in plan)
            {
                if (Rotate(document, step.Item, step.AngleDegrees) is { } failure)
                {
                    report.Failure(failure);
                }
                else
                {
                    count++;
                }
            }

            return count;
        });

        report.Headline = $"Rotated {rotated} of {plan.Count} column(s).";
        if (rotated == 0)
        {
            report.Outcome = RunOutcome.Failed;
        }

        report.Fact("Columns processed", plan.Count)
            .Fact("Rotated", rotated)
            .Fact("Step angle", string.Create(CultureInfo.CurrentCulture, $"{SequentialRotation.StepDegrees(plan.Count):0.000}°"));
        dialogs.ShowReport(report);
        return Result.Succeeded;
    }

    private static bool IsColumn(Element element) =>
        element is FamilyInstance && element.IsCategory(CategoryExtensions.Columns);

    /// <summary>The column's insertion point, or the middle of its location curve when slanted.</summary>
    private static XYZ? LocationOf(Element element) => element.Location switch
    {
        LocationPoint point => point.Point,
        LocationCurve curve => curve.Curve.Evaluate(0.5, true),
        _ => null,
    };

    /// <summary>Rotates about the column's own vertical axis; returns why it failed, or null.</summary>
    private static string? Rotate(Document document, FamilyInstance column, double degrees)
    {
        var origin = LocationOf(column);
        if (origin is null)
        {
            return $"Column {column.Id.Value}: no location point.";
        }

        try
        {
            var axis = Line.CreateBound(origin, new XYZ(origin.X, origin.Y, origin.Z + 1.0));
            ElementTransformUtils.RotateElement(document, column.Id, axis, Angle.DegreesToRadians(degrees));
            return null;
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            return $"Column {column.Id.Value}: {ex.Message}";
        }
    }
}
