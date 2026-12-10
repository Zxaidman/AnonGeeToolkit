using AnonGee.Revit.Hosting;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Data.ParameterSync;

/// <summary>Opens the modeless Parameter Sync window (or brings it to the front).</summary>
[Transaction(TransactionMode.Manual)]
public sealed class ParameterSyncCommand : AnonGeeCommand
{
    /// <summary>Ribbon, icon and window key.</summary>
    public const string ToolKey = "ParameterSync";

    /// <inheritdoc />
    protected override string ToolName => ParameterSyncViewModel.Title;

    /// <inheritdoc />
    protected override Result Run(UIApplication app)
    {
        var services = ServiceHost.Provider;
        services.GetRequiredService<IWindowManager>().ShowSingle(ToolKey, () =>
            new ParameterSyncWindow(new ParameterSyncViewModel(
                services.GetRequiredService<IParameterSyncRepository>(),
                services.GetRequiredService<IParameterSyncWorkbook>(),
                services.GetRequiredService<IDialogService>())));
        return Result.Succeeded;
    }
}
