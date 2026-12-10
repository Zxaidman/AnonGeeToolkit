using AnonGee.Features.Essentials.BulkTools;
using AnonGee.Features.Essentials.ExportSchedule;
using AnonGee.Features.Essentials.JoinPriority;
using AnonGee.Revit.Bulk;
using AnonGee.Features.Essentials.LinkManager;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Essentials;

/// <summary>Registers the Essential panel's services.</summary>
public static class EssentialsServiceCollectionExtensions
{
    /// <summary>Adds the services the Essential tools need.</summary>
    public static IServiceCollection AddEssentials(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddBulkFramework();
        services.AddSingleton<IBulkTargetRepository, RevitBulkTargetRepository>();
        services.AddSingleton<IJoinPriorityRepository, RevitJoinPriorityRepository>();
        services.AddSingleton<IScheduleRepository, RevitScheduleRepository>();
        services.AddSingleton<IScheduleWorkbookExporter, ScheduleWorkbookExporter>();
        services.AddSingleton<ILinkRepository, RevitLinkRepository>();
        return services;
    }
}
