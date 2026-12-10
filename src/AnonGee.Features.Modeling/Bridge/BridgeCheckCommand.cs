using System.IO;
using System.Globalization;
using System.Net.Http;
using System.Net.Sockets;
using AnonGee.Core.Bridge;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Results;
using AnonGee.Revit.Hosting;
using AnonGee.Revit.Threading;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Modeling.Bridge;

/// <summary>Dev › Bridge Check: ask the bridge whether it is running, from inside Revit. Read-only.</summary>
/// <remarks>
/// <para>Ported from <c>Dev.panel/col2.stack/Bridge Check.pushbutton</c> (0.6.1). It calls the
/// same URLs Excel calls, from the machine Revit is on, which takes the network out of the
/// question, and reports exactly what came back.</para>
/// <para><b>Deliberate change:</b> the probing happens after the command has returned, on a
/// worker thread, and the report is shown through the dispatcher once it is done. That keeps
/// Revit's thread free (no blocking HTTP wait inside a command) and, because Revit is idle
/// while it waits, lets this tool test <c>/status</c> too, which the pyRevit version could not:
/// it needs Revit idle, and Revit was busy running the tool.</para>
/// </remarks>
[Transaction(TransactionMode.ReadOnly)]
public sealed class BridgeCheckCommand : AnonGeeCommand
{
    /// <summary>The tool key (icon).</summary>
    public const string ToolKey = "BridgeCheck";

    private const string Title = "AnonGee · Bridge Check";
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan PingTimeout = TimeSpan.FromSeconds(5);

    /// <inheritdoc />
    protected override string ToolName => "Bridge Check";

    /// <inheritdoc />
    protected override Result Run(UIApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var services = ServiceHost.Provider;
        var server = services.GetRequiredService<BridgeServer>();
        var store = services.GetRequiredService<JobStore>();
        var dispatcher = services.GetRequiredService<IRevitDispatcher>();
        var dialogs = services.GetRequiredService<IDialogService>();

        var revit = $"{app.Application.VersionName} {app.Application.VersionBuild}";
        var document = app.ActiveUIDocument?.Document is { } open
            ? $"{open.Title} — {(string.IsNullOrEmpty(open.PathName) ? "(unsaved)" : open.PathName)}"
            : "none open";
        var facts = new Snapshot(server.IsListening, server.Port, server.State, server.Refusals, store.Root, revit, document);
        _ = CheckAsync(facts, dispatcher, dialogs);
        return Result.Succeeded;
    }

    private sealed record Snapshot(bool Listening, int? Port, string State, IReadOnlyList<string> Refusals, string Home, string Revit, string Document);

#pragma warning disable CA1031 // Bridge Check reports every failure, including its own; nothing reaches Revit.
    private static async Task CheckAsync(Snapshot facts, IRevitDispatcher dispatcher, IDialogService dialogs)
    {
        RunReport report;
        try
        {
            report = await ProbeAsync(facts).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            FileLog.Error("Bridge Check failed", ex);
            report = new RunReport(Title) { Headline = "Bridge Check itself failed.", Outcome = RunOutcome.Failed };
            report.Detail($"{ex.Message}").Detail("That is a bug in this tool, not in the bridge. The bridge may well be fine.");
        }

        try
        {
            await dispatcher.RunAsync(_ => dialogs.ShowReport(report)).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            FileLog.Error("Bridge Check could not show its report", ex);
            FileLog.Info(report.ToText());
        }
    }

    private static async Task<RunReport> ProbeAsync(Snapshot facts)
    {
        var port = facts.Port ?? BridgeContract.Port;
        var report = new RunReport(Title);
        report.Fact("Bridge home", facts.Home)
            .Fact("Add-in server", facts.State)
            .Fact("Probed", BridgeContract.Prefix(port))
            .Fact("Revit", facts.Revit)
            .Fact("Document", facts.Document);
        foreach (var refusal in facts.Refusals)
        {
            report.Detail($"port {refusal}");
        }

        var (open, why) = await PortOpenAsync(port).ConfigureAwait(false);
        var pingOk = false;
        bool? statusOk = null;
        using var client = new HttpClient();
        if (open)
        {
            var (pingBody, pingError) = await GetAsync(client, BridgeContract.Url(BridgeContract.RoutePing, port), PingTimeout).ConfigureAwait(false);
            pingOk = BridgeDiagnosis.PingOk(pingBody);
            report.Detail($"{BridgeContract.Url(BridgeContract.RoutePing, port)}").Detail($"  {pingBody ?? "no answer — " + pingError}");
            if (pingOk)
            {
                var (statusBody, statusError) = await GetAsync(client, BridgeContract.Url(BridgeContract.RouteStatus, port), BridgeServer.StatusTimeout + TimeSpan.FromSeconds(2)).ConfigureAwait(false);
                statusOk = BridgeDiagnosis.PingOk(statusBody);
                report.Detail($"{BridgeContract.Url(BridgeContract.RouteStatus, port)}").Detail($"  {statusBody ?? "no answer — " + statusError}");
            }
        }
        else
        {
            report.Detail($"nothing accepted a connection on {BridgeContract.Host}:{port}: {why}");
        }

        var (loaded, engine, registered, note) = PyRevitRecord(facts.Home);
        report.Fact("pyRevit routes", loaded.Length == 0
            ? "no startup record (pyRevit's bridge routes have not run, which is fine when the add-in serves them)"
            : $"loaded {loaded} on {(engine.Length > 0 ? engine : "?")}, routes {(registered ? "yes" : "NONE")}{(note.Length > 0 ? $" ({note})" : string.Empty)}");

        var verdict = BridgeDiagnosis.Judge(new BridgeProbe(facts.Listening, facts.Port, facts.State, open, pingOk, statusOk, loaded));
        report.Headline = verdict.Headline;
        report.Outcome = verdict.Healthy ? RunOutcome.Success : RunOutcome.Failed;
        foreach (var line in verdict.Advice)
        {
            report.Detail(line);
        }

        report.Detail("Read-only: no transaction, nothing written to the model, no undo step.");
        return report;
    }

    private static async Task<(bool Open, string Why)> PortOpenAsync(int port)
    {
        using var socket = new TcpClient();
        using var limit = new CancellationTokenSource(ProbeTimeout);
        try
        {
            await socket.ConnectAsync(BridgeContract.Host, port, limit.Token).ConfigureAwait(false);
            return (true, string.Empty);
        }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException)
        {
            return (false, ex is OperationCanceledException ? "timed out" : ex.Message);
        }
    }

    private static async Task<(string? Body, string Error)> GetAsync(HttpClient client, string url, TimeSpan timeout)
    {
        using var limit = new CancellationTokenSource(timeout);
        try
        {
            return (await client.GetStringAsync(new Uri(url), limit.Token).ConfigureAwait(false), string.Empty);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            return (null, ex is OperationCanceledException ? $"no answer within {timeout.TotalSeconds.ToString("0", CultureInfo.InvariantCulture)} s" : ex.Message);
        }
    }

    private static (string Loaded, string Engine, bool Registered, string Note) PyRevitRecord(string home)
    {
        var path = Path.Combine(home, BridgeContract.StartupRecord);
        try
        {
            return File.Exists(path) ? BridgeDiagnosis.StartupRecord(File.ReadAllText(path)) : (string.Empty, string.Empty, false, string.Empty);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (string.Empty, string.Empty, false, $"could not read {path}: {ex.Message}");
        }
    }
#pragma warning restore CA1031
}
