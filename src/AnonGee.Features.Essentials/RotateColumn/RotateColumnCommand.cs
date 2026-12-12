using AnonGee.Core.Bulk;
using AnonGee.Core.Elements;
using AnonGee.Core.Settings;
using AnonGee.Revit.Hosting;
using AnonGee.UI.Bulk;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Essentials.RotateColumn;

/// <summary>
/// Structure › Rotate Column: one modeless window that turns any number of columns by one rule.
/// The columns selected in Revit start ticked.
/// </summary>
/// <remarks>
/// 3.1.0 replaced the one-shot command (select, run, every column stepped) with this window; the
/// step rule is still offered as a mode. Rules: <see cref="Core.Columns.ColumnRotation"/>.
/// </remarks>
[Transaction(TransactionMode.Manual)] // Every change opens its own named transaction.
public sealed class RotateColumnCommand : AnonGeeCommand
{
    /// <summary>Window, icon and ribbon key.</summary>
    public const string Key = "RotateColumn";

    /// <summary>The tool name, as the window and the Undo menu show it.</summary>
    public const string Title = "Rotate Column";

    /// <inheritdoc />
    protected override string ToolName => Title;

    /// <inheritdoc />
    protected override Result Run(UIApplication app)
    {
        var services = ServiceHost.Provider;
        services.GetRequiredService<IWindowManager>().ShowSingle(Key, () =>
            new RotateColumnWindow(
                new RotateColumnViewModel(
                    services.GetRequiredService<IRotateColumnRepository>(),
                    new BulkKindPicker(services.GetRequiredService<ISettingsStore>(), "RotateColumn",
                        [BulkKinds.Get(BulkKinds.Columns)], [BulkKinds.Columns]))
                {
                    Selection = services.GetService<ISelectionSource>(),
                },
                Key));
        return Result.Succeeded;
    }
}
