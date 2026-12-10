using AnonGee.Features.Views.SectionBox;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Views;

/// <summary>Registers the view tools' services.</summary>
public static class ViewsServiceCollectionExtensions
{
    /// <summary>Adds the services the view tools need.</summary>
    public static IServiceCollection AddViews(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<ISectionBoxRepository, RevitSectionBoxRepository>();
        return services;
    }
}
