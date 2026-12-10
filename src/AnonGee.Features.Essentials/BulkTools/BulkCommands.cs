using AnonGee.Core.Bulk;
using AnonGee.Core.Settings;
using AnonGee.Revit.Bulk;
using AnonGee.Revit.Hosting;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Essentials.BulkTools;

/// <summary>Essential › Bulk Rename: one modeless window for every kind of named element.</summary>
[Transaction(TransactionMode.Manual)] // Every change opens its own named transaction.
public sealed class BulkRenameCommand : AnonGeeCommand
{
    /// <summary>Window and icon key.</summary>
    public const string Key = "BulkRename";

    /// <inheritdoc />
    protected override string ToolName => "Bulk Rename";

    /// <inheritdoc />
    protected override Result Run(UIApplication app)
    {
        var services = ServiceHost.Provider;
        services.GetRequiredService<IWindowManager>().ShowSingle(Key, () =>
            new BulkRenameWindow(
                new BulkRenameViewModel(
                    services.GetRequiredService<IBulkTargetRepository>(),
                    BulkPickers.For(services.GetRequiredService<ISettingsStore>(), services.GetRequiredService<IBulkKindRegistry>(), BulkCapabilities.Rename)),
                Key));
        return Result.Succeeded;
    }
}

/// <summary>Essential › Bulk Delete: one modeless window for every kind that can be deleted.</summary>
[Transaction(TransactionMode.Manual)] // Every change opens its own named transaction.
public sealed class BulkDeleteCommand : AnonGeeCommand
{
    /// <summary>Window and icon key.</summary>
    public const string Key = "BulkDelete";

    /// <inheritdoc />
    protected override string ToolName => "Bulk Delete";

    /// <inheritdoc />
    protected override Result Run(UIApplication app)
    {
        var services = ServiceHost.Provider;
        services.GetRequiredService<IWindowManager>().ShowSingle(Key, () =>
            new BulkDeleteWindow(
                new BulkDeleteViewModel(
                    services.GetRequiredService<IBulkTargetRepository>(),
                    services.GetRequiredService<IDialogService>(),
                    BulkPickers.For(services.GetRequiredService<ISettingsStore>(), services.GetRequiredService<IBulkKindRegistry>(), BulkCapabilities.Delete)),
                Key));
        return Result.Succeeded;
    }
}
