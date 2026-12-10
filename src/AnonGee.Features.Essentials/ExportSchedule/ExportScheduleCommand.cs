using AnonGee.Revit.Hosting;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Essentials.ExportSchedule;

/// <summary>Opens the modeless Export Schedule window (or brings it to the front).</summary>
/// <remarks>Ported from <c>Action.stack/Export Schedule.pushbutton</c>.</remarks>
[Transaction(TransactionMode.Manual)]
public sealed class ExportScheduleCommand : AnonGeeCommand
{
    /// <summary>Ribbon, icon and window key.</summary>
    public const string ToolKey = "ExportSchedule";

    /// <inheritdoc />
    protected override string ToolName => ExportScheduleViewModel.Title;

    /// <inheritdoc />
    protected override Result Run(UIApplication app)
    {
        var services = ServiceHost.Provider;
        services.GetRequiredService<IWindowManager>().ShowSingle(ToolKey, () =>
            new ExportScheduleWindow(new ExportScheduleViewModel(
                services.GetRequiredService<IScheduleRepository>(),
                services.GetRequiredService<IScheduleWorkbookExporter>(),
                services.GetRequiredService<IDialogService>())));
        return Result.Succeeded;
    }
}
