using AnonGee.Core.Bulk;
using AnonGee.Core.Settings;
using AnonGee.Features.Bulk.Shared;
using AnonGee.UI.Bulk;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Bulk.ViewFilters;

/// <summary>Labs › Bulk › View Filters.</summary>
[Transaction(TransactionMode.Manual)] // Every change opens its own named transaction.
public sealed class ViewFiltersCommand : BulkToolCommand
{
    /// <summary>Window and icon key.</summary>
    public const string ToolKey = "BulkViewFilters";

    /// <inheritdoc />
    protected override string ToolName => "Bulk View Filters";

    /// <inheritdoc />
    protected override string Key => ToolKey;

    /// <inheritdoc />
    protected override ToolWindow CreateWindow(IServiceProvider services) =>
        new ViewFiltersWindow(
            new ViewFiltersViewModel(
                services.GetRequiredService<IViewFiltersRepository>(),
                new BulkKindPicker(services.GetRequiredService<ISettingsStore>(), "Bulk.ViewFilters",
                    [BulkKinds.Get(BulkKinds.Views), BulkKinds.Get(BulkKinds.ViewTemplates)],
                    [BulkKinds.Views, BulkKinds.ViewTemplates])),
            ToolKey);
}
