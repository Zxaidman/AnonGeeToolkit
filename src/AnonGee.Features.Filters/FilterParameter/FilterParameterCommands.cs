using AnonGee.Revit.Hosting;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Filters.FilterParameter;

/// <summary>Opens the Filter Parameter window in one mode. The window is modeless and single per mode.</summary>
public abstract class FilterParameterCommand : AnonGeeCommand
{
    /// <summary>One or Multi.</summary>
    protected abstract FilterParameterMode Mode { get; }

    /// <summary>The ribbon key, also the window key and icon.</summary>
    protected abstract string ToolKey { get; }

    /// <inheritdoc/>
    protected override string ToolName => Mode == FilterParameterMode.Multi ? "Multi Filter Parameter" : "One Filter Parameter";

    /// <inheritdoc/>
    protected override Result Run(UIApplication app)
    {
        var services = ServiceHost.Provider;
        services.GetRequiredService<IWindowManager>().ShowSingle(ToolKey, () =>
            new FilterParameterWindow(new FilterParameterViewModel(Mode, services.GetRequiredService<IFilterParameterRepository>()), ToolKey));
        return Result.Succeeded;
    }
}

/// <summary>One Filter Parameter: one condition, one edit, previewed in the grid.</summary>
[Transaction(TransactionMode.Manual)]
public sealed class OneFilterParameterCommand : FilterParameterCommand
{
    /// <inheritdoc/>
    protected override FilterParameterMode Mode => FilterParameterMode.One;

    /// <inheritdoc/>
    protected override string ToolKey => "OneFilterParameter";
}

/// <summary>Multi Filter Parameter: several conditions (all / any) and several edits.</summary>
[Transaction(TransactionMode.Manual)]
public sealed class MultiFilterParameterCommand : FilterParameterCommand
{
    /// <inheritdoc/>
    protected override FilterParameterMode Mode => FilterParameterMode.Multi;

    /// <inheritdoc/>
    protected override string ToolKey => "MultiFilterParameter";
}
