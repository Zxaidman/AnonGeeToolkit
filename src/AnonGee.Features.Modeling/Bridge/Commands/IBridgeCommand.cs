using System.Text.Json.Nodes;
using AnonGee.Core.Bridge;
using Autodesk.Revit.UI;

namespace AnonGee.Features.Modeling.Bridge.Commands;

/// <summary>One bridge command: a name Excel can ask for, and the work it does on Revit's thread.</summary>
/// <remarks>
/// Ported from the <c>commands/*.py</c> modules, each of which exposed <c>run(uiapp, envelope)</c>.
/// A handler runs inside Revit's API context (the listener calls it through
/// <see cref="AnonGee.Revit.Threading.IRevitDispatcher"/>), opens and closes its own
/// transactions, and answers with plain data. It should never throw; when it does anyway the
/// runner turns the exception into a <c>failed</c> result, so one bad job never stops the next.
/// </remarks>
public interface IBridgeCommand
{
    /// <summary>The command name, as <see cref="BridgeRegistry"/> declares it (for example <c>columns.sync</c>).</summary>
    string Name { get; }

    /// <summary>Runs the job. Called on Revit's thread.</summary>
    CommandAnswer Run(UIApplication app, JsonObject envelope);
}
