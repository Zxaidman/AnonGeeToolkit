using AnonGee.Revit.Hosting;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Filters.ParameterCombine;

/// <summary>Opens Parameter Combine (modeless, one at a time).</summary>
[Transaction(TransactionMode.Manual)]
public sealed class ParameterCombineCommand : AnonGeeCommand
{
    /// <summary>The ribbon key, also the window key and icon.</summary>
    public const string ToolKey = "ParameterCombine";

    /// <inheritdoc/>
    protected override string ToolName => "Parameter Combination";

    /// <inheritdoc/>
    protected override Result Run(UIApplication app)
    {
        var services = ServiceHost.Provider;
        services.GetRequiredService<IWindowManager>().ShowSingle(ToolKey, () =>
            new ParameterCombineWindow(new ParameterCombineViewModel(services.GetRequiredService<ICombineRepository>()), ToolKey));
        return Result.Succeeded;
    }
}
