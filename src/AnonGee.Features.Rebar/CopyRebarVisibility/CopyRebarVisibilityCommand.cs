using AnonGee.Features.Rebar.Shared;
using AnonGee.Revit.Hosting;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Rebar.CopyRebarVisibility;

/// <summary>Essential › Rebar › Copy Rebar Visibility: opens the modeless window.</summary>
[Transaction(TransactionMode.Manual)]
public sealed class CopyRebarVisibilityCommand : AnonGeeCommand
{
    /// <inheritdoc />
    protected override string ToolName => "Copy Rebar Visibility";

    /// <inheritdoc />
    protected override Result Run(UIApplication app)
    {
        var services = ServiceHost.Provider;
        services.GetRequiredService<IWindowManager>().ShowSingle(CopyRebarVisibilityWindow.ToolKey, () =>
            new CopyRebarVisibilityWindow(new CopyRebarVisibilityViewModel(services.GetRequiredService<IRebarViewRepository>())));
        return Result.Succeeded;
    }
}
