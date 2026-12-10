using AnonGee.Core.Settings;
using AnonGee.Revit.Hosting;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Structural.AutoLevel;

/// <summary>Essential › Auto Level Manager: opens the modeless level manager (one per session).</summary>
[Transaction(TransactionMode.Manual)]
public sealed class AutoLevelCommand : AnonGeeCommand
{
    /// <summary>Ribbon, icon and window key.</summary>
    public const string ToolKey = "AutoLevel";

    /// <inheritdoc />
    protected override string ToolName => "Auto Level Manager";

    /// <inheritdoc />
    protected override Result Run(UIApplication app)
    {
        var services = ServiceHost.Provider;
        services.GetRequiredService<IWindowManager>().ShowSingle(ToolKey, () =>
            new AutoLevelWindow(
                new AutoLevelViewModel(
                    services.GetRequiredService<IAutoLevelRepository>(),
                    services.GetRequiredService<ICadTextReader>(),
                    services.GetRequiredService<IDialogService>(),
                    services.GetRequiredService<ISettingsStore>()),
                ToolKey));
        return Result.Succeeded;
    }
}
