using AnonGee.Features.Bulk.Duplicate;
using AnonGee.Features.Bulk.ParameterEdit;
using AnonGee.Features.Bulk.Purge;
using AnonGee.Features.Bulk.Renumber;
using AnonGee.Features.Bulk.ViewFilters;
using AnonGee.Features.Bulk.ViewTemplateApply;
using AnonGee.Features.Bulk.WorksetAssign;
using AnonGee.Revit.Bulk;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Bulk;

/// <summary>Registers the Bulk tools' services.</summary>
public static class BulkToolsServiceCollectionExtensions
{
    /// <summary>Adds the shared Bulk framework and every Bulk tool's repository.</summary>
    public static IServiceCollection AddBulkTools(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddBulkFramework();
        services.AddSingleton<IParameterEditRepository, RevitParameterEditRepository>();
        services.AddSingleton<IPurgeRepository, RevitPurgeRepository>();
        services.AddSingleton<IRenumberRepository, RevitRenumberRepository>();
        services.AddSingleton<IDuplicateRepository, RevitDuplicateRepository>();
        services.AddSingleton<IViewTemplateApplyRepository, RevitViewTemplateApplyRepository>();
        services.AddSingleton<IWorksetAssignRepository, RevitWorksetAssignRepository>();
        services.AddSingleton<IViewFiltersRepository, RevitViewFiltersRepository>();
        return services;
    }
}
