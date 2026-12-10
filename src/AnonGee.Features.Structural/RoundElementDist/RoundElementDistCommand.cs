using AnonGee.Core.Settings;
using AnonGee.Revit.Hosting;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Structural.RoundElementDist;

/// <summary>Essential › StrucBIM › Round Element Distance: opens the modeless window.</summary>
/// <remarks>Ported from <c>StrucBIM.stack/RoundElementDist.pushbutton</c> (1.1.0).</remarks>
[Transaction(TransactionMode.Manual)]
public sealed class RoundElementDistCommand : AnonGeeCommand
{
    /// <summary>Ribbon key, window key and icon folder.</summary>
    public const string ToolKey = "RoundElementDist";

    /// <inheritdoc />
    protected override string ToolName => "Round Element Distance";

    /// <inheritdoc />
    protected override Result Run(UIApplication app)
    {
        var services = ServiceHost.Provider;
        services.GetRequiredService<IWindowManager>().ShowSingle(ToolKey, () =>
            new RoundElementDistWindow(new RoundElementDistViewModel(
                services.GetRequiredService<IElementDistanceService>(),
                services.GetRequiredService<IDialogService>(),
                services.GetRequiredService<ISettingsStore>())));
        return Result.Succeeded;
    }
}
