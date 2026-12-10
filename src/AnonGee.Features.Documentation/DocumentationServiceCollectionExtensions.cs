using AnonGee.Features.Documentation.SheetManager;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Documentation;

/// <summary>Registers the documentation tools' services.</summary>
public static class DocumentationServiceCollectionExtensions
{
    /// <summary>Adds the services the documentation tools need.</summary>
    public static IServiceCollection AddDocumentationTools(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<ISheetManagerRepository, RevitSheetManagerRepository>();
        services.AddSingleton<ISheetListWorkbook, SheetListWorkbook>();
        return services;
    }
}
