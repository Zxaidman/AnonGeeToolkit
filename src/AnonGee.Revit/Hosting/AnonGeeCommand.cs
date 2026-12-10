using AnonGee.Core.Diagnostics;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace AnonGee.Revit.Hosting;

/// <summary>
/// Base class for every ribbon command: logs, and turns any exception into a
/// readable message instead of Revit's generic failure dialog.
/// </summary>
/// <remarks>
/// Commands stay thin: open a window or run one short transaction. Logic lives in
/// services and view models.
/// </remarks>
public abstract class AnonGeeCommand : IExternalCommand
{
    /// <summary>The tool's display name, used in messages and the log.</summary>
    protected abstract string ToolName { get; }

    /// <inheritdoc />
    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        ArgumentNullException.ThrowIfNull(commandData);
        try
        {
            FileLog.Info($"Run {ToolName}");
            return Run(commandData.Application);
        }
        catch (Autodesk.Revit.Exceptions.OperationCanceledException)
        {
            return Result.Cancelled; // The user pressed Esc during a pick.
        }
#pragma warning disable CA1031 // Report every failure to the user; never crash Revit.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"{ToolName} failed", ex);
            TaskDialog.Show(ToolName, $"{ex.Message}\n\nDetails are in the AnonGee log:\n{FileLog.Directory}");
            return Result.Failed;
        }
    }

    /// <summary>The command's work, inside Revit's API context.</summary>
    protected abstract Result Run(UIApplication app);
}
