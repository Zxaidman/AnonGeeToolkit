using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AnonGee.Revit.Bulk;

/// <summary>Registers the shared Bulk framework.</summary>
public static class BulkServiceCollectionExtensions
{
    /// <summary>
    /// Adds <see cref="IBulkKindRegistry"/> with every built-in kind. Safe to call from every
    /// feature project that uses it; the first registration wins.
    /// </summary>
    public static IServiceCollection AddBulkFramework(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton<IBulkKindRegistry>(_ => new BulkKindRegistry(BuiltInKindProviders.All));
        return services;
    }
}
