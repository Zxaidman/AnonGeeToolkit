using AnonGee.Core.Bulk;
using AnonGee.Core.Settings;
using AnonGee.Features.Bulk.Shared;
using AnonGee.Revit.Bulk;
using AnonGee.UI.Bulk;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Bulk.Purge;

/// <summary>Document › Bulk › Purge.</summary>
[Transaction(TransactionMode.Manual)] // Every change opens its own named transaction.
public sealed class PurgeCommand : BulkToolCommand
{
    /// <summary>Window and icon key.</summary>
    public const string ToolKey = "BulkPurge";

    /// <inheritdoc />
    protected override string ToolName => "Bulk Purge";

    /// <inheritdoc />
    protected override string Key => ToolKey;

    /// <inheritdoc />
    protected override ToolWindow CreateWindow(IServiceProvider services) =>
        new PurgeWindow(
            new PurgeViewModel(
                services.GetRequiredService<IPurgeRepository>(),
                new BulkKindPicker(services.GetRequiredService<ISettingsStore>(), "Bulk.Purge",
                    services.GetRequiredService<IBulkKindRegistry>().Kinds(BulkCapabilities.Purge),
                    [BulkKinds.FamilyTypes, BulkKinds.Families, BulkKinds.Materials])),
            ToolKey);
}
