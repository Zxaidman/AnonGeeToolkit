using AnonGee.Core.Bulk;
using AnonGee.Core.Settings;
using AnonGee.Features.Bulk.Shared;
using AnonGee.Revit.Bulk;
using AnonGee.UI.Bulk;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Bulk.ViewTemplateApply;

/// <summary>Document › Bulk › View Template Apply.</summary>
[Transaction(TransactionMode.Manual)] // Every change opens its own named transaction.
public sealed class ViewTemplateApplyCommand : BulkToolCommand
{
    /// <summary>Window and icon key.</summary>
    public const string ToolKey = "BulkViewTemplateApply";

    /// <inheritdoc />
    protected override string ToolName => "Bulk View Template Apply";

    /// <inheritdoc />
    protected override string Key => ToolKey;

    /// <inheritdoc />
    protected override ToolWindow CreateWindow(IServiceProvider services) =>
        new ViewTemplateApplyWindow(
            new ViewTemplateApplyViewModel(
                services.GetRequiredService<IViewTemplateApplyRepository>(),
                new BulkKindPicker(services.GetRequiredService<ISettingsStore>(), "Bulk.ViewTemplateApply",
                    services.GetRequiredService<IBulkKindRegistry>().Kinds(BulkCapabilities.ApplyToViews),
                    [BulkKinds.ViewTemplates, BulkKinds.Filters])),
            ToolKey);
}
