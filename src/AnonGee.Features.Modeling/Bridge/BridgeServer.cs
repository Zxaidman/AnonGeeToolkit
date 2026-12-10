using System.IO;
using System.Globalization;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AnonGee.Core.Bridge;
using AnonGee.Core.Diagnostics;
using AnonGee.Revit.Threading;
using Autodesk.Revit.UI;

namespace AnonGee.Features.Modeling.Bridge;

/// <summary>
/// The bridge's HTTP routes, served by the add-in itself: <c>GET /anongee/ping</c>,
/// <c>GET /anongee/status</c>, <c>GET /anongee/jobs</c> and <c>POST /anongee/jobs</c> on
/// <c>http://localhost:48884/</c>, exactly as pyRevit's Routes server served them from
/// <c>startup.py</c>, so the Excel macro does not change.
/// </summary>
/// <remarks>
/// <para><b>Design.</b> <see cref="HttpListener"/> (http.sys) on a <c>localhost</c> prefix, which
/// a standard user may bind without a URL reservation. Requests are answered on worker threads,
/// so <c>/ping</c> answers even while Revit is busy; <c>/status</c> is the one route that needs
/// the model and goes through <see cref="IRevitDispatcher"/>, with a time limit, so it proves
/// the marshalling exactly as the External Event did. <c>POST /jobs</c> only ever writes the job
/// file (same envelope, same folder, same answer as before) and nudges the runner: the job
/// folder stays the contract, and the fallback when something else owns the port.</para>
/// <para><b>Port.</b> 48884 first, then the next free one up to 48892, which is the range the
/// macro searches by calling <c>/ping</c>. When pyRevit's Routes server already has 48884 (both
/// installed), this server takes the next port and says so; the macro finds whichever answers
/// first, and a job written by either lands in the same folder for the same runner.</para>
/// <para><b>Lifecycle.</b> <see cref="Start"/>, <see cref="Stop"/> and <see cref="Dispose"/>
/// never throw: a port that will not bind is a state with a reason, shown by Bridge Check and
/// the Listener window, not an exception in Revit's startup.</para>
/// <para><b>Hardening.</b> A <c>POST</c> that carries an <c>Origin</c> header is refused: that
/// header is what a browser adds, and no web page should be able to queue model changes on
/// this machine. Excel's HTTP object sends none.</para>
/// </remarks>
public sealed class BridgeServer : IDisposable
{
    /// <summary>How long <c>/status</c> waits for Revit to become idle.</summary>
    public static readonly TimeSpan StatusTimeout = TimeSpan.FromSeconds(20);

    private const int MaxBodyBytes = 1 << 20;
    private const int RecentLimit = 20;

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly IRevitDispatcher _dispatcher;
    private readonly JobStore _store;
    private readonly BridgeJobRunner _runner;
    private readonly object _gate = new();
    private HttpListener? _listener;
    private CancellationTokenSource? _stopping;
    private int _counter;
    private bool _disposed;

    /// <summary>Creates the server. It does not listen until <see cref="Start"/>.</summary>
    public BridgeServer(IRevitDispatcher dispatcher, JobStore store, BridgeJobRunner runner)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
    }

    /// <summary>True while a port is bound.</summary>
    public bool IsListening
    {
        get
        {
            lock (_gate)
            {
                return _listener is { IsListening: true };
            }
        }
    }

    /// <summary>The bound port, or null.</summary>
    public int? Port { get; private set; }

    /// <summary>What happened at the last start or stop, in a sentence.</summary>
    public string State { get; private set; } = "not started";

    /// <summary>Every port tried at the last start, and why each was refused.</summary>
    public IReadOnlyList<string> Refusals { get; private set; } = [];

    /// <summary>The routes this server answers, as <c>/ping</c> reports them.</summary>
    public static IReadOnlyList<string> Routes { get; } = ["GET /ping", "GET /status", "POST /jobs", "GET /jobs"];

    /// <summary>
    /// Binds the first free port from 48884 and starts answering. Returns true when listening.
    /// Never throws.
    /// </summary>
    public bool Start()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return false;
            }

            if (_listener is { IsListening: true })
            {
                return true;
            }

            if (!HttpListener.IsSupported)
            {
                State = "this system does not support HttpListener, so the add-in cannot serve the bridge routes";
                return false;
            }

            var refused = new List<string>();
            for (var port = BridgeContract.Port; port <= BridgeContract.Port + BridgeContract.PortSearchRange; port++)
            {
                var listener = new HttpListener();
                listener.Prefixes.Add(BridgeContract.Prefix(port));
                try
                {
                    listener.Start();
                }
                catch (HttpListenerException ex)
                {
                    refused.Add($"{port}: {Explain(ex)}");
                    listener.Close();
                    if (ex.ErrorCode == 5)
                    {
                        break; // Access denied applies to every port alike; trying the rest only repeats it.
                    }

                    continue;
                }

                _listener = listener;
                _stopping = new CancellationTokenSource();
                Port = port;
                Refusals = refused;
                State = port == BridgeContract.Port
                    ? $"listening on {BridgeContract.Prefix(port)}"
                    : $"listening on {BridgeContract.Prefix(port)} because {BridgeContract.Port} was taken (pyRevit's Routes server, or another Revit). Excel finds it by asking /ping on each port.";
                FileLog.Info($"Bridge: {State}");
                _ = ServeAsync(listener, _stopping.Token);
                return true;
            }

            Refusals = refused;
            Port = null;
            State = $"not listening: no port from {BridgeContract.Port} to {BridgeContract.Port + BridgeContract.PortSearchRange} would bind. {(refused.Count > 0 ? refused[^1] : string.Empty)}";
            FileLog.Info($"Bridge: {State}");
            return false;
        }
    }

    /// <summary>Stops answering and frees the port. Never throws.</summary>
    public void Stop()
    {
        lock (_gate)
        {
            if (_listener is null)
            {
                return;
            }

            try
            {
                _stopping?.Cancel();
                _listener.Close();
            }
            catch (ObjectDisposedException ex)
            {
                FileLog.Info($"Bridge: already closed: {ex.Message}");
            }

            _stopping?.Dispose();
            _stopping = null;
            _listener = null;
            Port = null;
            State = "stopped";
            FileLog.Info("Bridge: stopped");
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Stop();
        _disposed = true;
    }

    /// <summary>The <c>/ping</c> answer. Needs nothing from Revit.</summary>
    public JsonObject Ping() => new()
    {
        ["ok"] = true,
        ["api"] = BridgeContract.ApiName,
        ["bridge"] = BridgeContract.BridgeVersion,
        ["engine"] = new JsonObject
        {
            ["implementation"] = "AnonGee add-in (C#)",
            ["version"] = RuntimeInformation.FrameworkDescription,
            ["platform"] = RuntimeInformation.OSDescription,
        },
        ["extension"] = Assembly.GetExecutingAssembly().Location,
        ["bridge_home"] = _store.Root,
        ["commands_endpoint"] = $"/{BridgeContract.ApiName}/{BridgeContract.RouteJobs}",
        ["routes"] = new JsonArray(Routes.Select(r => (JsonNode?)JsonValue.Create(r)).ToArray()),
        ["revit_context"] = false,
        ["port"] = Port,
        ["watching"] = _runner.IsWatching,
    };

    /// <summary>The <c>/status</c> answer, read on Revit's thread.</summary>
    public static JsonObject Status(UIApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var answer = new JsonObject
        {
            ["ok"] = true,
            ["api"] = BridgeContract.ApiName,
            ["bridge"] = BridgeContract.BridgeVersion,
            ["revit_context"] = true,
            ["document"] = null,
            ["revit"] = $"{app.Application.VersionName} {app.Application.VersionBuild}",
            ["user"] = app.Application.Username,
        };
        if (app.ActiveUIDocument?.Document is not { } document)
        {
            answer["note"] = "no document is open";
            return answer;
        }

        answer["document"] = new JsonObject
        {
            ["title"] = document.Title,
            ["path"] = document.PathName,
            ["workshared"] = document.IsWorkshared,
            ["read_only"] = document.IsReadOnly,
        };
        return answer;
    }

    /// <summary>
    /// Accepts a posted job: gives it an id when it has none, stamps it, writes it to the outbox.
    /// The answer tells the macro where the result will appear. Never throws.
    /// </summary>
    public JsonObject Submit(string body)
    {
        JsonNode? parsed;
        try
        {
            parsed = JsonNode.Parse(body);
        }
        catch (JsonException ex)
        {
            return Refuse($"the body is not JSON: {ex.Message}");
        }

        if (parsed is not JsonObject envelope)
        {
            return Refuse("the job is not an object");
        }

        var command = BridgeEnvelope.Text(envelope, "command").Trim();
        if (command.Length == 0)
        {
            return Refuse("the job names no command");
        }

        var id = BridgeEnvelope.Text(envelope, "jobId");
        if (id.Length == 0)
        {
            id = BridgeEnvelope.JobId(DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture), Interlocked.Increment(ref _counter));
        }

        envelope["jobId"] = id;
        envelope["received"] = BridgeResult.Timestamp(DateTime.Now);
        if (BridgeEnvelope.Text(envelope, "envelope").Length == 0)
        {
            envelope["envelope"] = BridgeContract.EnvelopeVersion;
        }

        try
        {
            _store.WriteJob(envelope);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return Refuse($"the job could not be written: {ex.Message}");
        }

        _runner.Nudge();
        return new JsonObject
        {
            ["ok"] = true,
            ["status"] = BridgeContract.StatusQueued,
            ["jobId"] = id,
            ["command"] = command,
            ["home"] = _store.Root,
            ["resultTsv"] = _store.ResultTsvPath(id),
            ["resultJson"] = _store.ResultJsonPath(id),
            ["watching"] = _runner.IsWatching,
        };
    }

    /// <summary>The <c>GET /jobs</c> answer: the last few jobs and where each got to.</summary>
    public JsonObject Listing()
    {
        try
        {
            return new JsonObject { ["ok"] = true, ["home"] = _store.Root, ["jobs"] = JobStore.ToJson(_store.Recent(RecentLimit)) };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new JsonObject { ["ok"] = false, ["note"] = ex.Message };
        }
    }

    private static JsonObject Refuse(string note) => new() { ["ok"] = false, ["status"] = BridgeContract.StatusRejected, ["note"] = note };

    private static string Explain(HttpListenerException ex) => ex.ErrorCode switch
    {
        5 => $"access denied ({ex.Message}). A standard user may only listen on a localhost prefix; if this persists, an administrator can reserve it once with: netsh http add urlacl url={BridgeContract.Prefix()} user=%USERNAME%",
        32 or 183 => $"already in use ({ex.Message})",
        _ => $"{ex.Message} (error {ex.ErrorCode.ToString(CultureInfo.InvariantCulture)})",
    };

#pragma warning disable CA1031 // A request that fails is answered with an error; nothing a client sends may reach Revit as an exception.
    private async Task ServeAsync(HttpListener listener, CancellationToken stopping)
    {
        while (!stopping.IsCancellationRequested)
        {
            HttpListenerContext context;
            try
            {
                context = await listener.GetContextAsync().ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException)
            {
                if (!stopping.IsCancellationRequested)
                {
                    FileLog.Error("Bridge: the listener stopped unexpectedly", ex);
                    State = $"stopped unexpectedly: {ex.Message}";
                }

                return;
            }

            _ = Task.Run(() => AnswerAsync(context, stopping), CancellationToken.None);
        }
    }

    private async Task AnswerAsync(HttpListenerContext context, CancellationToken stopping)
    {
        try
        {
            var (code, body) = await RouteAsync(context.Request, stopping).ConfigureAwait(false);
            await WriteAsync(context.Response, code, body).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            FileLog.Error("Bridge: a request failed", ex);
            try
            {
                await WriteAsync(context.Response, 500, new JsonObject { ["ok"] = false, ["note"] = ex.Message }).ConfigureAwait(false);
            }
            catch (Exception inner)
            {
                FileLog.Info($"Bridge: could not answer a failed request: {inner.Message}");
            }
        }
    }

    private async Task<(int Code, JsonObject Body)> RouteAsync(HttpListenerRequest request, CancellationToken stopping)
    {
        var path = (request.Url?.AbsolutePath ?? string.Empty).TrimEnd('/');
        var prefix = "/" + BridgeContract.ApiName + "/";
        var route = path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? path[prefix.Length..].ToLowerInvariant() : string.Empty;
        var method = request.HttpMethod.ToUpperInvariant();
        switch (route, method)
        {
            case (BridgeContract.RoutePing, "GET"):
                return (200, Ping());
            case (BridgeContract.RouteStatus, "GET"):
                return await StatusAsync(stopping).ConfigureAwait(false);
            case (BridgeContract.RouteJobs, "GET"):
                return (200, Listing());
            case (BridgeContract.RouteJobs, "POST"):
                if (!string.IsNullOrEmpty(request.Headers["Origin"]))
                {
                    return (403, Refuse("jobs are not accepted from a web page"));
                }

                if (request.ContentLength64 > MaxBodyBytes)
                {
                    return (413, Refuse("the job is too large; a job names a workbook, it does not carry one"));
                }

                using (var reader = new StreamReader(request.InputStream, request.ContentEncoding ?? Encoding.UTF8))
                {
                    return (200, Submit(await reader.ReadToEndAsync(stopping).ConfigureAwait(false)));
                }

            default:
                return (404, new JsonObject { ["ok"] = false, ["note"] = $"no route {method} {path}. This server answers {string.Join(", ", Routes)} under /{BridgeContract.ApiName}/." });
        }
    }

    private async Task<(int Code, JsonObject Body)> StatusAsync(CancellationToken stopping)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        limit.CancelAfter(StatusTimeout);
        try
        {
            return (200, await _dispatcher.RunAsync(Status, limit.Token).ConfigureAwait(false));
        }
        catch (OperationCanceledException)
        {
            return (503, new JsonObject
            {
                ["ok"] = false,
                ["revit_context"] = false,
                ["note"] = $"Revit did not become idle within {StatusTimeout.TotalSeconds.ToString(CultureInfo.InvariantCulture)} s (a dialog or a long command is open). The server is up; /ping answers.",
            });
        }
    }

    private static async Task WriteAsync(HttpListenerResponse response, int code, JsonObject body)
    {
        var bytes = Encoding.UTF8.GetBytes(body.ToJsonString(Indented));
        response.StatusCode = code;
        response.ContentType = "application/json; charset=utf-8";
        response.ContentLength64 = bytes.Length;
        await response.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
        response.Close();
    }
#pragma warning restore CA1031
}
