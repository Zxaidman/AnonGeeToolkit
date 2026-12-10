using AnonGee.Features.Rebar.Shared;
using AnonGee.Revit.Hosting;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Rebar.ObscuredRebar;

/// <summary>Essential › Rebar › Obscured Rebar: opens the modeless window.</summary>
[Transaction(TransactionMode.Manual)]
public sealed class ObscuredRebarCommand : AnonGeeCommand
{
    /// <inheritdoc />
    protected override string ToolName => "Obscured Rebar";

    /// <inheritdoc />
    protected override Result Run(UIApplication app)
    {
        var services = ServiceHost.Provider;
        services.GetRequiredService<IWindowManager>().ShowSingle(ObscuredRebarWindow.ToolKey, () =>
            new ObscuredRebarWindow(new ObscuredRebarViewModel(services.GetRequiredService<IRebarViewRepository>())));
        return Result.Succeeded;
    }
}
