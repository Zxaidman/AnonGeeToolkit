using AnonGee.Revit.Hosting;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Modeling.Inp;

/// <summary>Core › FramewinToBIM: build a concrete frame from a FRAMEWIN .inp file and write its bill of quantities.</summary>
/// <remarks>
/// Ported from <c>Core.panel/BIM.stack/FramewinToBIM.pushbutton</c>. The concrete column, beam
/// and floor types are detected and preselected; the bill of quantities follows every build.
/// Shares its parser, plan and creation path with <see cref="BimGenerationCommand"/>.
/// </remarks>
[Transaction(TransactionMode.Manual)]
public sealed class FramewinToBimCommand : AnonGeeCommand
{
    /// <summary>The tool key (icon and single-instance key).</summary>
    public const string ToolKey = "FramewinToBim";

    /// <inheritdoc />
    protected override string ToolName => "FramewinToBIM";

    /// <inheritdoc />
    protected override Result Run(UIApplication app)
    {
        var services = ServiceHost.Provider;
        services.GetRequiredService<IWindowManager>().ShowSingle(ToolKey, () =>
            new InpBuildWindow(new InpBuildViewModel(InpTool.Framewin, services.GetRequiredService<IInpBuildService>(), services.GetRequiredService<IDialogService>()), ToolKey));
        return Result.Succeeded;
    }
}
