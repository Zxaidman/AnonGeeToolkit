using AnonGee.Core.Filters;
using AnonGee.Features.Filters.FilterViewManager;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Filters;

/// <summary>Registers the services of the Filters tools.</summary>
public static class FiltersServiceCollectionExtensions
{
    /// <summary>Adds the services the Filters tools need. Called once by the add-in at startup.</summary>
    public static IServiceCollection AddFilterTools(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<IFilterViewRepository, RevitFilterViewRepository>();
        services.AddSingleton<FilterViewLog>();

        // One store for the window and the pane: the same files, paths and version stamp.
        services.AddSingleton(_ => new FilterRuleStore(version: typeof(FiltersServiceCollectionExtensions).Assembly.GetName().Version?.ToString()));
        return services;
    }
}
