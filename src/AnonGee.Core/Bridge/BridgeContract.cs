namespace AnonGee.Core.Bridge;

/// <summary>
/// The fixed names both ends of the Excel bridge agree on: the URL, the folders, the file
/// suffixes, the envelope version and the result statuses.
/// </summary>
/// <remarks>
/// <para>Ported from <c>anongee_toolkit/bridge/{envelope,jobs}.py</c> and <c>startup.py</c>.
/// The Excel macro (<c>bridge/excel/modAnonGeeBridge.bas</c>) builds its URL from the same
/// three parts (host, port, API name) and reads the result files these suffixes name, so none
/// of them may change without changing the macro in the same release.</para>
/// <para>The transport is a folder, not a module: an HTTP POST only writes a job file into the
/// outbox, and the listener answers into the inbox. That is why the pyRevit route and this
/// add-in can serve the same workbook interchangeably.</para>
/// </remarks>
public static class BridgeContract
{
    /// <summary>The API name, the first path segment of every route.</summary>
    public const string ApiName = "anongee";

    /// <summary>The host Excel calls.</summary>
    public const string Host = "localhost";

    /// <summary>The port Excel calls first.</summary>
    public const int Port = 48884;

    /// <summary>
    /// How many ports past <see cref="Port"/> are tried when it is taken. The macro searches the
    /// same range (<c>PORT_SEARCH_RANGE</c>) when a call to the default port gets no answer.
    /// </summary>
    public const int PortSearchRange = 8;

    /// <summary>Overrides the bridge home for both engines.</summary>
    public const string EnvironmentHome = "ANONGEE_BRIDGE_HOME";

    /// <summary>The folder jobs are written to.</summary>
    public const string Outbox = "outbox";

    /// <summary>The folder answers are written to.</summary>
    public const string Inbox = "inbox";

    /// <summary>A queued job.</summary>
    public const string JobSuffix = ".job.json";

    /// <summary>A claimed job.</summary>
    public const string RunningSuffix = ".running.json";

    /// <summary>The canonical answer.</summary>
    public const string ResultSuffix = ".result.json";

    /// <summary>The same answer, flat, for a VBA macro.</summary>
    public const string TsvSuffix = ".result.tsv";

    /// <summary>What a half-written file is called until it is renamed into place.</summary>
    public const string PartialSuffix = ".partial";

    /// <summary>The record pyRevit's startup script writes beside the folders.</summary>
    public const string StartupRecord = "startup.json";

    /// <summary>The envelope version this build reads and writes. Both ends check the major part.</summary>
    public const string EnvelopeVersion = "1.0";

    /// <summary>The bridge version reported by <c>/ping</c>.</summary>
    public const string BridgeVersion = "3.0.0";

    /// <summary>Written, not yet picked up.</summary>
    public const string StatusQueued = "queued";

    /// <summary>The listener has claimed it.</summary>
    public const string StatusRunning = "running";

    /// <summary>It finished (a dry run with errors is still a finished job that wrote nothing).</summary>
    public const string StatusDone = "done";

    /// <summary>It started and could not finish.</summary>
    public const string StatusFailed = "failed";

    /// <summary>It never started.</summary>
    public const string StatusRejected = "rejected";

    /// <summary>The route that answers without Revit.</summary>
    public const string RoutePing = "ping";

    /// <summary>The route that answers through Revit's API context.</summary>
    public const string RouteStatus = "status";

    /// <summary>The route that queues (POST) and lists (GET) jobs.</summary>
    public const string RouteJobs = "jobs";

    /// <summary>The URL prefix for a port, ending in a slash (what an HTTP listener registers).</summary>
    public static string Prefix(int port = Port) => $"http://{Host}:{port.ToString(System.Globalization.CultureInfo.InvariantCulture)}/{ApiName}/";

    /// <summary>The full URL of a route on a port.</summary>
    public static string Url(string route, int port = Port) => Prefix(port) + route;
}
