using AnonGee.Core.Filters;
using AnonGee.Revit.Hosting;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Filters.FilterViewManager;

/// <summary>Opens Filter View Manager (modeless, one at a time).</summary>
[Transaction(TransactionMode.Manual)]
public sealed class FilterViewManagerCommand : AnonGeeCommand
{
    /// <summary>The ribbon key, also the window key and icon.</summary>
    public const string ToolKey = "FilterViewManager";

    /// <inheritdoc/>
    protected override string ToolName => "Filter View Manager";

    /// <inheritdoc/>
    protected override Result Run(UIApplication app)
    {
        var services = ServiceHost.Provider;
        services.GetRequiredService<IWindowManager>().ShowSingle(ToolKey, () =>
            new FilterViewManagerWindow(prompts => new FilterViewManagerViewModel(
                services.GetRequiredService<IFilterViewRepository>(),
                services.GetRequiredService<FilterRuleStore>(),
                services.GetRequiredService<IDialogService>(),
                services.GetRequiredService<FilterViewLog>(),
                prompts), ToolKey));
        return Result.Succeeded;
    }
}
