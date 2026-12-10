using System.Text.Json;
using System.Text.Json.Nodes;

namespace AnonGee.Core.Bridge;

/// <summary>What Bridge Check found, as plain facts.</summary>
/// <param name="AddInListening">True when this add-in's own server has a port.</param>
/// <param name="AddInPort">That port, or null.</param>
/// <param name="AddInState">The server's own sentence about itself.</param>
/// <param name="PortOpen">Something accepted a connection on the port that was probed.</param>
/// <param name="PingAnswered"><c>/ping</c> answered with JSON saying ok.</param>
/// <param name="StatusAnswered"><c>/status</c> answered through Revit (null when not asked).</param>
/// <param name="PyRevitLoaded">When pyRevit's startup script last ran ("" when it never has).</param>
public sealed record BridgeProbe(bool AddInListening, int? AddInPort, string AddInState, bool PortOpen, bool PingAnswered, bool? StatusAnswered, string PyRevitLoaded);

/// <summary>The verdict Bridge Check shows: one headline, how it went, and what to do.</summary>
/// <param name="Headline">One sentence.</param>
/// <param name="Healthy">True when Excel can reach Revit.</param>
/// <param name="Advice">What to do next, in order.</param>
public sealed record BridgeVerdict(string Headline, bool Healthy, IReadOnlyList<string> Advice);

/// <summary>
/// Bridge Check's reasoning, separated from the probing so it can be tested. When Excel gets no
/// answer there are five reasons and they look identical from Excel: the server is off, it did
/// not start, Revit is busy, no document is open, or a local port is blocked.
/// </summary>
/// <remarks>Ported from <c>Bridge Check.pushbutton/script.py</c> (0.6.1) <c>report</c>, re-aimed at the add-in's own server.</remarks>
public static class BridgeDiagnosis
{
    /// <summary>The verdict for <paramref name="probe"/>.</summary>
    public static BridgeVerdict Judge(BridgeProbe probe)
    {
        ArgumentNullException.ThrowIfNull(probe);
        var advice = new List<string>();
        if (!probe.PortOpen)
        {
            advice.Add(probe.AddInListening
                ? "The add-in says it is listening but nothing answered on its port. A firewall or security product may be blocking localhost; check the AnonGee log."
                : $"The add-in's server is not listening: {probe.AddInState}");
            advice.Add("Open Bridge Listener, which tries the port again, or restart Revit.");
            if (probe.PyRevitLoaded.Length > 0)
            {
                advice.Add($"pyRevit's bridge routes were loaded at {probe.PyRevitLoaded}; if you rely on them instead, switch the Routes server on in pyRevit Settings and restart Revit.");
            }

            return new BridgeVerdict($"NOTHING IS LISTENING on {BridgeContract.Host}:{probe.AddInPort ?? BridgeContract.Port}", false, advice);
        }

        if (!probe.PingAnswered)
        {
            advice.Add($"Something is on the port but /ping does not answer. Another program may have {probe.AddInPort ?? BridgeContract.Port}.");
            return new BridgeVerdict("The port is open but the bridge does not answer.", false, advice);
        }

        if (probe.StatusAnswered == false)
        {
            advice.Add("/ping answers but /status did not: the server is up, the hand-over to Revit is not. A modal dialog or a long command was probably open; close it and run this again.");
            return new BridgeVerdict("The bridge is up, but Revit did not answer through it.", false, advice);
        }

        if (!probe.AddInListening)
        {
            advice.Add("The answer came from another server (pyRevit's routes, or another Revit session), not from this add-in. Jobs still land in the same folder.");
        }

        advice.Add("Jobs only run while Bridge Listener is watching.");
        return new BridgeVerdict("The bridge is up.", true, advice);
    }

    /// <summary>
    /// Reads pyRevit's <c>startup.json</c>: (loaded, engine, registered, note). Empty values when
    /// it is missing or will not parse.
    /// </summary>
    public static (string Loaded, string Engine, bool Registered, string Note) StartupRecord(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return (string.Empty, string.Empty, false, string.Empty);
        }

        try
        {
            if (JsonNode.Parse(json) is not JsonObject record)
            {
                return (string.Empty, string.Empty, false, string.Empty);
            }

            var engine = record["engine"] is JsonObject facts ? BridgeEnvelope.Text(facts, "implementation") : string.Empty;
            return (BridgeEnvelope.Text(record, "loaded"), engine, BridgeEnvelope.Truthy(record["registered"]), BridgeEnvelope.Text(record, "note"));
        }
        catch (JsonException)
        {
            return (string.Empty, string.Empty, false, "the startup record is not valid JSON");
        }
    }

    /// <summary>True when a <c>/ping</c> body is JSON with <c>ok</c> true.</summary>
    public static bool PingOk(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return false;
        }

        try
        {
            return JsonNode.Parse(body) is JsonObject answer && BridgeEnvelope.Truthy(answer["ok"]);
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
