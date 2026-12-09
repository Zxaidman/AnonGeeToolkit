using AnonGee.Revit.Hosting;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Essentials.BulkTools;

/// <summary>Opens a modeless Bulk Delete window for one target kind.</summary>
public abstract class BulkDeleteCommand : AnonGeeCommand
{
    /// <summary>Which elements this button deletes.</summary>
    protected abstract BulkTarget Target { get; }

    /// <inheritdoc />
    protected override string ToolName => $"Delete {BulkTargetInfo.For(Target).Title}";

    /// <inheritdoc />
    protected override Result Run(UIApplication app)
    {
        var services = ServiceHost.Provider;
        var iconKey = $"BulkDelete.{Target}";
        services.GetRequiredService<IWindowManager>().ShowSingle(iconKey, () =>
            new BulkDeleteWindow(
                new BulkDeleteViewModel(Target, services.GetRequiredService<IBulkTargetRepository>(), services.GetRequiredService<IDialogService>()),
                iconKey));
        return Result.Succeeded;
    }
}

/// <summary>Opens a modeless Bulk Rename window for one target kind.</summary>
public abstract class BulkRenameCommand : AnonGeeCommand
{
    /// <summary>Which elements this button renames.</summary>
    protected abstract BulkTarget Target { get; }

    /// <inheritdoc />
    protected override string ToolName => $"Rename {BulkTargetInfo.For(Target).Title}";

    /// <inheritdoc />
    protected override Result Run(UIApplication app)
    {
        var services = ServiceHost.Provider;
        var iconKey = $"BulkRename.{Target}";
        services.GetRequiredService<IWindowManager>().ShowSingle(iconKey, () =>
            new BulkRenameWindow(
                new BulkRenameViewModel(Target, services.GetRequiredService<IBulkTargetRepository>()),
                iconKey));
        return Result.Succeeded;
    }
}

// Revit needs one concrete IExternalCommand class per ribbon button.
// Transaction mode is Manual everywhere: every change opens its own named transaction.

/// <summary>Essential › Bulk Delete › Fill Patterns.</summary>
[Transaction(TransactionMode.Manual)]
public sealed class BulkDeleteFillPatternsCommand : BulkDeleteCommand
{
    /// <inheritdoc />
    protected override BulkTarget Target => BulkTarget.FillPatterns;
}

/// <summary>Essential › Bulk Delete › Line Patterns.</summary>
[Transaction(TransactionMode.Manual)]
public sealed class BulkDeleteLinePatternsCommand : BulkDeleteCommand
{
    /// <inheritdoc />
    protected override BulkTarget Target => BulkTarget.LinePatterns;
}

/// <summary>Essential › Bulk Delete › Line Styles.</summary>
[Transaction(TransactionMode.Manual)]
public sealed class BulkDeleteLineStylesCommand : BulkDeleteCommand
{
    /// <inheritdoc />
    protected override BulkTarget Target => BulkTarget.LineStyles;
}

/// <summary>Essential › Bulk Rename › Fill Patterns.</summary>
[Transaction(TransactionMode.Manual)]
public sealed class BulkRenameFillPatternsCommand : BulkRenameCommand
{
    /// <inheritdoc />
    protected override BulkTarget Target => BulkTarget.FillPatterns;
}

/// <summary>Essential › Bulk Rename › Line Patterns.</summary>
[Transaction(TransactionMode.Manual)]
public sealed class BulkRenameLinePatternsCommand : BulkRenameCommand
{
    /// <inheritdoc />
    protected override BulkTarget Target => BulkTarget.LinePatterns;
}

/// <summary>Essential › Bulk Rename › Line Styles.</summary>
[Transaction(TransactionMode.Manual)]
public sealed class BulkRenameLineStylesCommand : BulkRenameCommand
{
    /// <inheritdoc />
    protected override BulkTarget Target => BulkTarget.LineStyles;
}
