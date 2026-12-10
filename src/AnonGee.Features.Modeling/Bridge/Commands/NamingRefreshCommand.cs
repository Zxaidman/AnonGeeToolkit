using System.Text.Json.Nodes;
using AnonGee.Core.Bridge;
using AnonGee.Core.Structural;
using Autodesk.Revit.UI;

namespace AnonGee.Features.Modeling.Bridge.Commands;

/// <summary><c>naming.refresh</c>: recompute the NAMING sheet's Example, Fields and What-it-names cells.</summary>
/// <remarks>
/// Ported from <c>commands/naming.py</c>. Touches no model: it reads the workbook and answers with
/// cells for the macro to write back, only those whose value differs. The rules are in
/// <see cref="NamingRefresh"/>.
/// </remarks>
internal sealed class NamingRefreshCommand : IBridgeCommand
{
    /// <inheritdoc />
    public string Name => BridgeRegistry.Naming;

    /// <inheritdoc />
    public CommandAnswer Run(UIApplication app, JsonObject envelope)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var workbook = BridgeWorkbook.Path(envelope);
        if (workbook.Length == 0)
        {
            return new CommandAnswer(
                new Dictionary<string, object?> { ["read"] = 0, ["refreshed"] = 0 },
                [new BridgeFinding("Error", NamingPatterns.Sheet, null, string.Empty, "the job names no workbook")],
                string.Empty);
        }

        var read = BridgeWorkbook.Read(workbook);
        return NamingRefresh.Run(read.Sheets, read.Findings);
    }
}
