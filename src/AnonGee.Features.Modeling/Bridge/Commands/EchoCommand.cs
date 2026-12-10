using System.Text.Json.Nodes;
using AnonGee.Core.Bridge;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitException = Autodesk.Revit.Exceptions.ApplicationException;

namespace AnonGee.Features.Modeling.Bridge.Commands;

/// <summary><c>bridge.echo</c>: prove a job got from Excel into Revit and back. Never writes.</summary>
/// <remarks>Ported from <c>commands/echo.py</c>: the open model's title and path, how many levels and grids it has, and the options as received.</remarks>
internal sealed class EchoCommand : IBridgeCommand
{
    /// <inheritdoc />
    public string Name => BridgeRegistry.Echo;

    /// <inheritdoc />
    public CommandAnswer Run(UIApplication app, JsonObject envelope)
    {
        ArgumentNullException.ThrowIfNull(app);
        var summary = new Dictionary<string, object?>(StringComparer.Ordinal) { ["read"] = 0, ["written"] = 0 };
        var findings = new List<BridgeFinding>();
        if (app.ActiveUIDocument?.Document is not { } document)
        {
            return new CommandAnswer(summary, findings, "no document is open — nothing to report on");
        }

        summary["title"] = document.Title;
        summary["path"] = string.IsNullOrEmpty(document.PathName) ? "(unsaved)" : document.PathName;
        var read = 0;
        foreach (var (label, kind) in new[] { ("levels", typeof(Level)), ("grids", typeof(Grid)) })
        {
            try
            {
                var count = new FilteredElementCollector(document).OfClass(kind).WhereElementIsNotElementType().GetElementCount();
                summary[label] = count;
                read += count;
            }
            catch (RevitException ex)
            {
                findings.Add(BridgeFinding.Of("Warning", null, $"could not count {label}: {ex.Message}"));
            }
        }

        summary["read"] = read;
        foreach (var name in new[] { "dryRun", "onConflict", "keyParameter" })
        {
            summary["option." + name] = BridgeEnvelope.Plain(BridgeEnvelope.Option(envelope, name));
        }

        return new CommandAnswer(summary, findings, "nothing was written; this command never writes");
    }
}
