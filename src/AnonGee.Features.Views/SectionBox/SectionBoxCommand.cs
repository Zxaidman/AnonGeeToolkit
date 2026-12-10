using AnonGee.Core.Settings;
using AnonGee.Revit.Hosting;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Views.SectionBox;

/// <summary>Opens the modeless Section and Callout Box window (or brings it to the front).</summary>
[Transaction(TransactionMode.Manual)] // Create opens its own named transaction.
public sealed class SectionBoxCommand : AnonGeeCommand
{
    /// <summary>Ribbon, icon and window key.</summary>
    public const string ToolKey = "SectionBox";

    /// <inheritdoc />
    protected override string ToolName => SectionBoxViewModel.Title;

    /// <inheritdoc />
    protected override Result Run(UIApplication app)
    {
        var services = ServiceHost.Provider;
        services.GetRequiredService<IWindowManager>().ShowSingle(ToolKey, () =>
            new SectionBoxWindow(new SectionBoxViewModel(
                services.GetRequiredService<ISectionBoxRepository>(),
                services.GetRequiredService<IDialogService>(),
                services.GetRequiredService<ISettingsStore>())));
        return Result.Succeeded;
    }
}
