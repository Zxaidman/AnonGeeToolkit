using AnonGee.Revit.Hosting;
using AnonGee.UI.Appearance;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.App.Settings;

/// <summary>Opens the add-in's Settings window (or brings it to the front).</summary>
[Transaction(TransactionMode.ReadOnly)]
public sealed class SettingsCommand : AnonGeeCommand
{
    /// <summary>Ribbon, icon and window key.</summary>
    public const string ToolKey = "Settings";

    /// <inheritdoc />
    protected override string ToolName => "AnonGee Settings";

    /// <inheritdoc />
    protected override Result Run(UIApplication app)
    {
        var services = ServiceHost.Provider;
        services.GetRequiredService<IWindowManager>().ShowSingle(ToolKey, () =>
            new SettingsWindow(new SettingsViewModel(services.GetRequiredService<AppearanceService>())));
        return Result.Succeeded;
    }
}
