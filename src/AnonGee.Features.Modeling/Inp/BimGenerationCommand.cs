using AnonGee.Revit.Hosting;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Modeling.Inp;

/// <summary>Core › BIM Generation: build a structural model from a PLANWIN / FRAMEWIN .inp file (modeless window, one at a time).</summary>
/// <remarks>
/// Ported from <c>Core.panel/BIM.stack/BIMGeneration.pushbutton</c> (1.0.0). Shares its parser,
/// plan and creation path with <see cref="FramewinToBimCommand"/>; see <see cref="InpBuildViewModel"/>.
/// </remarks>
[Transaction(TransactionMode.Manual)]
public sealed class BimGenerationCommand : AnonGeeCommand
{
    /// <summary>The tool key (icon and single-instance key).</summary>
    public const string ToolKey = "BimGeneration";

    /// <inheritdoc />
    protected override string ToolName => "BIM Generation";

    /// <inheritdoc />
    protected override Result Run(UIApplication app)
    {
        var services = ServiceHost.Provider;
        services.GetRequiredService<IWindowManager>().ShowSingle(ToolKey, () =>
            new InpBuildWindow(new InpBuildViewModel(InpTool.BimGeneration, services.GetRequiredService<IInpBuildService>(), services.GetRequiredService<IDialogService>()), ToolKey));
        return Result.Succeeded;
    }
}
