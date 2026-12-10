using AnonGee.Revit.Hosting;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Modeling.Bridge;

/// <summary>Dev › Bridge Listener: opens the modeless listener window (one at a time).</summary>
/// <remarks>
/// Ported from <c>Dev.panel/col2.stack/Bridge Listener.pushbutton</c> (0.4.1). Opening the
/// window does not start watching; the button in it does, and closing it stops, as before.
/// The HTTP routes are already up (started with Revit by <see cref="BridgeStartup"/>); if they
/// are not, opening the window tries once more.
/// </remarks>
[Transaction(TransactionMode.Manual)]
public sealed class BridgeListenerCommand : AnonGeeCommand
{
    /// <inheritdoc />
    protected override string ToolName => "Bridge Listener";

    /// <inheritdoc />
    protected override Result Run(UIApplication app)
    {
        var services = ServiceHost.Provider;
        var server = services.GetRequiredService<BridgeServer>();
        if (!server.IsListening)
        {
            server.Start();
        }

        services.GetRequiredService<IWindowManager>().ShowSingle(BridgeListenerWindow.ToolKey, () =>
            new BridgeListenerWindow(new BridgeListenerViewModel(services.GetRequiredService<BridgeJobRunner>(), server)));
        return Result.Succeeded;
    }
}
