using AnonGee.Revit.Hosting;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Modeling.RcAutomation;

/// <summary>Dev › RC Automation: opens the modeless RC Automation window (one at a time).</summary>
/// <remarks>Ported from <c>Dev.panel/col2.stack/RC Automation.pushbutton</c> (0.7.0).</remarks>
[Transaction(TransactionMode.Manual)]
public sealed class RcAutomationCommand : AnonGeeCommand
{
    /// <inheritdoc />
    protected override string ToolName => "RC Automation";

    /// <inheritdoc />
    protected override Result Run(UIApplication app)
    {
        var services = ServiceHost.Provider;
        services.GetRequiredService<IWindowManager>().ShowSingle(RcAutomationWindow.ToolKey, () =>
            new RcAutomationWindow(new RcAutomationViewModel(
                services.GetRequiredService<IRcAutomationService>(),
                services.GetRequiredService<IDialogService>())));
        return Result.Succeeded;
    }
}
