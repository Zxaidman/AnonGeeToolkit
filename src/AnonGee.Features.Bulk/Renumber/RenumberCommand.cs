using AnonGee.Core.Bulk;
using AnonGee.Core.Settings;
using AnonGee.Features.Bulk.Shared;
using AnonGee.Revit.Bulk;
using AnonGee.UI.Bulk;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Bulk.Renumber;

/// <summary>Document › Bulk › Renumber.</summary>
[Transaction(TransactionMode.Manual)] // Every change opens its own named transaction.
public sealed class RenumberCommand : BulkToolCommand
{
    /// <summary>Window and icon key.</summary>
    public const string ToolKey = "BulkRenumber";

    /// <inheritdoc />
    protected override string ToolName => "Bulk Renumber";

    /// <inheritdoc />
    protected override string Key => ToolKey;

    /// <inheritdoc />
    protected override ToolWindow CreateWindow(IServiceProvider services) =>
        new RenumberWindow(
            new RenumberViewModel(
                services.GetRequiredService<IRenumberRepository>(),
                new BulkKindPicker(services.GetRequiredService<ISettingsStore>(), "Bulk.Renumber",
                    services.GetRequiredService<IBulkKindRegistry>().Kinds(BulkCapabilities.Renumber),
                    [BulkKinds.Sheets, BulkKinds.Rooms, BulkKinds.Doors])),
            ToolKey);
}
