using AnonGee.Revit.Hosting;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Essentials.LinkManager;

/// <summary>Labs › Link Manager: one modeless window for every Revit and CAD link.</summary>
[Transaction(TransactionMode.Manual)] // Each action opens its own transaction, or none for Revit link loading.
public sealed class LinkManagerCommand : AnonGeeCommand
{
    /// <summary>Window and icon key.</summary>
    public const string Key = "LinkManager";

    /// <inheritdoc />
    protected override string ToolName => "Link Manager";

    /// <inheritdoc />
    protected override Result Run(UIApplication app)
    {
        var services = ServiceHost.Provider;
        services.GetRequiredService<IWindowManager>().ShowSingle(Key, () =>
            new LinkManagerWindow(
                new LinkManagerViewModel(
                    services.GetRequiredService<ILinkRepository>(),
                    services.GetRequiredService<IDialogService>()),
                Key));
        return Result.Succeeded;
    }
}
