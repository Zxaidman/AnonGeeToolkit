using AnonGee.Core.Bulk;
using AnonGee.Core.Settings;
using AnonGee.Features.Bulk.Shared;
using AnonGee.Revit.Bulk;
using AnonGee.UI.Bulk;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Bulk.Duplicate;

/// <summary>Document › Bulk › Duplicate.</summary>
[Transaction(TransactionMode.Manual)] // Every change opens its own named transaction.
public sealed class DuplicateCommand : BulkToolCommand
{
    /// <summary>Window and icon key.</summary>
    public const string ToolKey = "BulkDuplicate";

    /// <inheritdoc />
    protected override string ToolName => "Bulk Duplicate";

    /// <inheritdoc />
    protected override string Key => ToolKey;

    /// <inheritdoc />
    protected override ToolWindow CreateWindow(IServiceProvider services) =>
        new DuplicateWindow(
            new DuplicateViewModel(
                services.GetRequiredService<IDuplicateRepository>(),
                new BulkKindPicker(services.GetRequiredService<ISettingsStore>(), "Bulk.Duplicate",
                    services.GetRequiredService<IBulkKindRegistry>().Kinds(BulkCapabilities.Duplicate),
                    [BulkKinds.Views, BulkKinds.Sheets, BulkKinds.ViewTemplates])),
            ToolKey);
}
