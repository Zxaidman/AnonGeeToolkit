using AnonGee.Core.Settings;
using AnonGee.Revit.Hosting;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Structural.ConvertFloor;

/// <summary>Essential › StrucBIM › Convert Floor: opens the modeless window.</summary>
/// <remarks>
/// Ported from <c>StrucBIM.stack/ConvertFloor.pushbutton</c> (Convert Slab 1.4.1). When slabs are
/// already selected the window plans them as it opens, like the pyRevit button did; otherwise
/// the user presses Select Slabs.
/// </remarks>
[Transaction(TransactionMode.Manual)]
public sealed class ConvertFloorCommand : AnonGeeCommand
{
    /// <summary>Ribbon key, window key and icon folder.</summary>
    public const string ToolKey = "ConvertFloor";

    /// <inheritdoc />
    protected override string ToolName => "Convert Floor";

    /// <inheritdoc />
    protected override Result Run(UIApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var services = ServiceHost.Provider;
        var hasSelection = app.ActiveUIDocument?.Selection.GetElementIds().Count > 0;
        services.GetRequiredService<IWindowManager>().ShowSingle(ToolKey, () =>
            new ConvertFloorWindow(
                new ConvertFloorViewModel(
                    services.GetRequiredService<ISlabConversionService>(),
                    services.GetRequiredService<IDialogService>(),
                    services.GetRequiredService<ISettingsStore>()),
                selectOnOpen: hasSelection));
        return Result.Succeeded;
    }
}
