using AnonGee.Core.Settings;
using AnonGee.Revit.Hosting;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Structural.ConvertColumn;

/// <summary>Labs › Convert Column: opens the modeless window (Structural Column ↔ Structural Wall).</summary>
/// <remarks>When columns or walls are already selected the window plans them as it opens.</remarks>
[Transaction(TransactionMode.Manual)]
public sealed class ConvertColumnCommand : AnonGeeCommand
{
    /// <summary>Ribbon key, window key and icon folder.</summary>
    public const string ToolKey = "ConvertColumn";

    /// <inheritdoc />
    protected override string ToolName => "Convert Column";

    /// <inheritdoc />
    protected override Result Run(UIApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var services = ServiceHost.Provider;
        var hasSelection = app.ActiveUIDocument?.Selection.GetElementIds().Count > 0;
        services.GetRequiredService<IWindowManager>().ShowSingle(ToolKey, () =>
            new ConvertColumnWindow(
                new ConvertColumnViewModel(
                    services.GetRequiredService<IColumnWallConversionService>(),
                    services.GetRequiredService<IDialogService>(),
                    services.GetRequiredService<ISettingsStore>()),
                selectOnOpen: hasSelection));
        return Result.Succeeded;
    }
}
