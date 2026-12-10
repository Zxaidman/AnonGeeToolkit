using AnonGee.Features.Annotation.TagAnnotate;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Annotation;

/// <summary>Registers the annotation tools' services.</summary>
public static class AnnotationServiceCollectionExtensions
{
    /// <summary>Adds the services the annotation tools need.</summary>
    public static IServiceCollection AddAnnotationTools(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<ITagAnnotateRepository, RevitTagAnnotateRepository>();
        return services;
    }
}
