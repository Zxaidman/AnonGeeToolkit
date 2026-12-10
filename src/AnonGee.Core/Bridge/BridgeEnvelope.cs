using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AnonGee.Core.Bridge;

/// <summary>
/// The command envelope Excel posts: which command, which workbook and sheet, and options.
/// Never the data: Revit opens the workbook itself with the reader that already handles every
/// format, so a payload of rows cannot disagree with it.
/// </summary>
/// <remarks>
/// Ported from <c>bridge/envelope.py</c>. Kept as a <see cref="JsonObject"/> rather than a
/// class: it crosses a process boundary as JSON, read by VBA at one end, and anything a
/// newer workbook adds must survive the round trip untouched.
/// </remarks>
public static class BridgeEnvelope
{
    /// <summary>Which side wins where the workbook and the model disagree: the workbook, by default.</summary>
    public const string ConflictWorkbook = "workbook";

    /// <summary>The option defaults. Nothing is written unless <c>dryRun</c> is switched off.</summary>
    public static IReadOnlyDictionary<string, object> DefaultOptions { get; } = new Dictionary<string, object>(StringComparer.Ordinal)
    {
        ["dryRun"] = true,
        ["onConflict"] = ConflictWorkbook,
        ["keyParameter"] = "Mark",
    };

    /// <summary>
    /// <c>("20260822-140311", 7)</c> gives <c>"20260822-140311-0007"</c>. The stamp is passed in so
    /// a test can name a job; the counter separates two presses in the same second.
    /// </summary>
    public static string JobId(string stamp, int counter = 0) => $"{stamp}-{counter.ToString("0000", CultureInfo.InvariantCulture)}";

    /// <summary>An envelope ready to be written, with the default options filled in.</summary>
    public static JsonObject NewJob(string command, string workbook = "", string sheet = "", IReadOnlyDictionary<string, object?>? options = null, string id = "")
    {
        var settings = new JsonObject();
        foreach (var (key, value) in DefaultOptions)
        {
            settings[key] = BridgeResult.ToNode(value);
        }

        foreach (var (key, value) in options ?? new Dictionary<string, object?>())
        {
            settings[key] = BridgeResult.ToNode(value);
        }

        return new JsonObject
        {
            ["envelope"] = EnvelopeVersionValue(),
            ["jobId"] = id,
            ["command"] = command,
            ["workbook"] = workbook,
            ["sheet"] = sheet,
            ["options"] = settings,
        };
    }

    /// <summary>
    /// What is wrong with this envelope, as sentences. Empty means usable. A caller that refuses
    /// something owes the user a reason, which a boolean cannot give.
    /// </summary>
    public static IReadOnlyList<string> Problems(JsonNode? envelope)
    {
        if (envelope is not JsonObject job)
        {
            return ["the job is not an object"];
        }

        var found = new List<string>();
        var version = Text(job, "envelope");
        if (version.Length == 0)
        {
            found.Add("the job does not say which envelope version it is");
        }
        else if (Major(version) != Major(BridgeContract.EnvelopeVersion))
        {
            found.Add($"this job is envelope {version} and this build reads {BridgeContract.EnvelopeVersion} — update the workbook or the add-in so the two agree");
        }

        if (Text(job, "command").Trim().Length == 0)
        {
            found.Add("the job names no command");
        }

        if (Text(job, "jobId").Trim().Length == 0)
        {
            found.Add("the job has no id");
        }

        if (job.TryGetPropertyValue("options", out var options) && options is not null and not JsonObject)
        {
            found.Add("options is not an object");
        }

        return found;
    }

    /// <summary>A top-level field as text ("" when absent or null). Numbers and booleans print as JSON writes them.</summary>
    public static string Text(JsonObject? envelope, string name)
    {
        if (envelope is null || !envelope.TryGetPropertyValue(name, out var node) || node is null)
        {
            return string.Empty;
        }

        return node is JsonValue value && value.TryGetValue<string>(out var text) ? text : node.ToJsonString();
    }

    /// <summary>One option, with the default behind it, then <paramref name="fallback"/>. Never throws.</summary>
    public static JsonNode? Option(JsonObject? envelope, string name, JsonNode? fallback = null)
    {
        if (envelope is not null && envelope.TryGetPropertyValue("options", out var options) && options is JsonObject map && map.TryGetPropertyValue(name, out var value))
        {
            return value;
        }

        return DefaultOptions.TryGetValue(name, out var preset) ? BridgeResult.ToNode(preset) : fallback;
    }

    /// <summary>
    /// An option read the way Python reads it in an <c>if</c>: false, 0, "", null and an empty
    /// object are false; anything else is true. <c>dryRun</c> defaults to true.
    /// </summary>
    public static bool OptionIsTrue(JsonObject? envelope, string name, bool fallback = false) =>
        Truthy(Option(envelope, name, JsonValue.Create(fallback)));

    /// <summary>An option as text ("" when absent).</summary>
    public static string OptionText(JsonObject? envelope, string name)
    {
        var node = Option(envelope, name);
        return node is JsonValue value && value.TryGetValue<string>(out var text) ? text : node?.ToJsonString() ?? string.Empty;
    }

    /// <summary>Python truthiness of a JSON value.</summary>
    public static bool Truthy(JsonNode? node) => node switch
    {
        null => false,
        JsonObject map => map.Count > 0,
        JsonArray list => list.Count > 0,
        // By kind, not TryGetValue: a value made from an int answers TryGetValue<double> false.
        _ => node.GetValueKind() switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False or JsonValueKind.Null or JsonValueKind.Undefined => false,
            JsonValueKind.String => node.GetValue<string>().Length > 0,
            JsonValueKind.Number => double.TryParse(node.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && number != 0,
            _ => true,
        },
    };

    /// <summary>
    /// A JSON value as the plain value Python would hold: bool, long, double or string. Objects
    /// and arrays come back as their JSON text. Used where an option is echoed into a summary.
    /// </summary>
    public static object? Plain(JsonNode? node) => node switch
    {
        null => null,
        JsonValue value when value.TryGetValue<bool>(out var flag) => flag,
        JsonValue value when value.TryGetValue<string>(out var text) => text,
        JsonValue value when value.TryGetValue<long>(out var whole) => whole,
        JsonValue value when value.TryGetValue<double>(out var number) => number,
        _ => node.ToJsonString(),
    };

    private static JsonValue EnvelopeVersionValue() => JsonValue.Create(BridgeContract.EnvelopeVersion);

    private static string Major(string version) => version.Split('.')[0];
}
