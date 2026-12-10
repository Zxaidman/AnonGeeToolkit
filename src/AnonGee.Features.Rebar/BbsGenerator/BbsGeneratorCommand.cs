using AnonGee.Core.Settings;
using AnonGee.Revit.Hosting;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Rebar.BbsGenerator;

/// <summary>Dev › BBS Generator: opens the modeless window.</summary>
[Transaction(TransactionMode.Manual)]
public sealed class BbsGeneratorCommand : AnonGeeCommand
{
    /// <inheritdoc />
    protected override string ToolName => "BBS Generator";

    /// <inheritdoc />
    protected override Result Run(UIApplication app)
    {
        var services = ServiceHost.Provider;
        services.GetRequiredService<IWindowManager>().ShowSingle(BbsGeneratorWindow.ToolKey, () =>
            new BbsGeneratorWindow(new BbsGeneratorViewModel(
                services.GetRequiredService<IBbsRebarReader>(),
                services.GetRequiredService<IDialogService>(),
                services.GetRequiredService<ISettingsStore>(),
                services.GetRequiredService<IParameterListEditor>())));
        return Result.Succeeded;
    }
}
