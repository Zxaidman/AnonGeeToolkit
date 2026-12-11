using AnonGee.Core.Bulk;
using AnonGee.Core.Settings;
using AnonGee.Features.Bulk.Shared;
using AnonGee.Revit.Bulk;
using AnonGee.UI.Bulk;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Bulk.ParameterEdit;

/// <summary>Document › Bulk › Parameter Edit.</summary>
[Transaction(TransactionMode.Manual)] // Every change opens its own named transaction.
public sealed class ParameterEditCommand : BulkToolCommand
{
    /// <summary>Window and icon key.</summary>
    public const string ToolKey = "BulkParameterEdit";

    /// <inheritdoc />
    protected override string ToolName => "Bulk Parameter Edit";

    /// <inheritdoc />
    protected override string Key => ToolKey;

    /// <inheritdoc />
    protected override ToolWindow CreateWindow(IServiceProvider services) =>
        new ParameterEditWindow(
            new ParameterEditViewModel(
                services.GetRequiredService<IParameterEditRepository>(),
                new BulkKindPicker(services.GetRequiredService<ISettingsStore>(), "Bulk.ParameterEdit",
                    services.GetRequiredService<IBulkKindRegistry>().Kinds(BulkCapabilities.EditParameters),
                    [BulkKinds.Sheets, BulkKinds.Views, BulkKinds.Doors])),
            ToolKey);
}
