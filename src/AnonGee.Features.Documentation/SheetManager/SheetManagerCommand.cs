using AnonGee.Core.Settings;
using AnonGee.Revit.Hosting;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Documentation.SheetManager;

/// <summary>Labs › Sheet Manager: one modeless window for sheets from Excel and viewport alignment.</summary>
[Transaction(TransactionMode.Manual)] // Every change opens its own named transaction.
public sealed class SheetManagerCommand : AnonGeeCommand
{
    /// <summary>Window and icon key.</summary>
    public const string Key = "SheetManager";

    /// <inheritdoc />
    protected override string ToolName => "Sheet Manager";

    /// <inheritdoc />
    protected override Result Run(UIApplication app)
    {
        var services = ServiceHost.Provider;
        var dialogs = services.GetRequiredService<IDialogService>();
        services.GetRequiredService<IWindowManager>().ShowSingle(Key, () =>
            new SheetManagerWindow(
                new SheetManagerViewModel(
                    services.GetRequiredService<ISheetManagerRepository>(),
                    new SheetImportViewModel(
                        services.GetRequiredService<ISheetListWorkbook>(),
                        dialogs,
                        services.GetRequiredService<ISettingsStore>()),
                    dialogs),
                Key));
        return Result.Succeeded;
    }
}
