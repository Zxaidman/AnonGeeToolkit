using AnonGee.Features.ModelHealth.Health;
using AnonGee.Revit.Hosting;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.ModelHealth;

/// <summary>Labs › Model Health: one modeless, read-only window per session.</summary>
[Transaction(TransactionMode.ReadOnly)] // Reads and selects; never changes the model.
public sealed class ModelHealthCommand : AnonGeeCommand
{
    /// <summary>Window and icon key.</summary>
    public const string Key = "ModelHealth";

    /// <inheritdoc />
    protected override string ToolName => ModelHealthViewModel.ToolTitle;

    /// <inheritdoc />
    protected override Result Run(UIApplication app)
    {
        var services = ServiceHost.Provider;
        services.GetRequiredService<IWindowManager>().ShowSingle(Key, () =>
            new ModelHealthWindow(
                new ModelHealthViewModel(
                    services.GetRequiredService<IModelHealthRepository>(),
                    services.GetRequiredService<IReportExporter>(),
                    services.GetRequiredService<IDialogService>()),
                Key));
        return Result.Succeeded;
    }
}
