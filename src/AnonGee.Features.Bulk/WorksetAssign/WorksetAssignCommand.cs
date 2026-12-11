using AnonGee.Core.Bulk;
using AnonGee.Core.Settings;
using AnonGee.Features.Bulk.Shared;
using AnonGee.Revit.Bulk;
using AnonGee.UI.Bulk;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Bulk.WorksetAssign;

/// <summary>Document › Bulk › Workset Assign.</summary>
[Transaction(TransactionMode.Manual)] // Every change opens its own named transaction.
public sealed class WorksetAssignCommand : BulkToolCommand
{
    /// <summary>Window and icon key.</summary>
    public const string ToolKey = "BulkWorksetAssign";

    /// <inheritdoc />
    protected override string ToolName => "Bulk Workset Assign";

    /// <inheritdoc />
    protected override string Key => ToolKey;

    /// <inheritdoc />
    protected override ToolWindow CreateWindow(IServiceProvider services) =>
        new WorksetAssignWindow(
            new WorksetAssignViewModel(
                services.GetRequiredService<IWorksetAssignRepository>(),
                new BulkKindPicker(services.GetRequiredService<ISettingsStore>(), "Bulk.WorksetAssign",
                    services.GetRequiredService<IBulkKindRegistry>().Kinds(BulkCapabilities.AssignWorkset),
                    [BulkKinds.Walls, BulkKinds.Floors, BulkKinds.Doors])),
            ToolKey);
}
