using AnonGee.Core.Settings;
using AnonGee.Revit.Hosting;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Essentials.JoinPriority;

/// <summary>Opens the modeless Join Priority window (or brings it to the front).</summary>
/// <remarks>Ported from <c>Modify.stack/JoinPriority.pushbutton</c>.</remarks>
[Transaction(TransactionMode.Manual)]
public sealed class JoinPriorityCommand : AnonGeeCommand
{
    /// <summary>Ribbon, icon and window key.</summary>
    public const string ToolKey = "JoinPriority";

    /// <inheritdoc />
    protected override string ToolName => JoinPriorityViewModel.Title;

    /// <inheritdoc />
    protected override Result Run(UIApplication app)
    {
        var services = ServiceHost.Provider;
        services.GetRequiredService<IWindowManager>().ShowSingle(ToolKey, () =>
            new JoinPriorityWindow(new JoinPriorityViewModel(
                services.GetRequiredService<IJoinPriorityRepository>(),
                services.GetRequiredService<IDialogService>(),
                services.GetRequiredService<ISettingsStore>())));
        return Result.Succeeded;
    }
}
