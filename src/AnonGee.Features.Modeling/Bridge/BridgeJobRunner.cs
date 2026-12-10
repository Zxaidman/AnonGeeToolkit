using System.IO;
using System.Globalization;
using System.Text.Json.Nodes;
using AnonGee.Core.Bridge;
using AnonGee.Core.Diagnostics;
using AnonGee.Features.Modeling.Bridge.Commands;
using AnonGee.Revit.Threading;
using Autodesk.Revit.UI;

namespace AnonGee.Features.Modeling.Bridge;

/// <summary>
/// Watches the outbox and runs each job on Revit's thread, one at a time, while someone is
/// watching (the Bridge Listener window).
/// </summary>
/// <remarks>
/// <para>Replaces the pyRevit listener's Idling callback and its private ExternalEvent. A
/// background timer does the cheapest possible thing (one directory listing every
/// <see cref="ScanInterval"/>); finding a job it claims it with an atomic rename, so two Revit
/// sessions watching one folder never run the same job twice, and hands it to
/// <see cref="IRevitDispatcher"/>, which runs it when Revit is idle. Nothing ever runs inside the
/// timer: a job that takes a minute must not hold anything but itself.</para>
/// <para>A job that fails becomes a result file saying so. The runner does not stop: one bad job
/// must not take the next five with it. Nothing here throws into Revit.</para>
/// <para>Jobs written by pyRevit's routes (when pyRevit, not the add-in, owns the port) land in
/// the same folder with the same contract, so they run here too.</para>
/// </remarks>
public sealed class BridgeJobRunner : IDisposable
{
    /// <summary>How often the outbox is looked at while watching.</summary>
    public static readonly TimeSpan ScanInterval = TimeSpan.FromSeconds(1.5);

    private const int LogLimit = 40;

    private readonly IRevitDispatcher _dispatcher;
    private readonly BridgeCommandSet _commands;
    private readonly JobStore _store;
    private readonly Timer _timer;
    private readonly List<string> _log = [];
    private readonly object _gate = new();
    private int _busy;
    private volatile bool _watching;
    private bool _disposed;

    /// <summary>Creates a runner over <paramref name="store"/>. It does not watch until asked.</summary>
    public BridgeJobRunner(IRevitDispatcher dispatcher, BridgeCommandSet commands, JobStore store)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _commands = commands ?? throw new ArgumentNullException(nameof(commands));
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _timer = new Timer(_ => Scan(), null, Timeout.Infinite, Timeout.Infinite);
    }

    /// <summary>Raised (on a worker thread) when the log or the watching state changes.</summary>
    public event EventHandler? Changed;

    /// <summary>True while jobs are being picked up.</summary>
    public bool IsWatching => _watching;

    /// <summary>The job folder.</summary>
    public JobStore Store => _store;

    /// <summary>The commands this build can run.</summary>
    public BridgeCommandSet Commands => _commands;

    /// <summary>The last line of the log, or "".</summary>
    public string LastLine
    {
        get
        {
            lock (_gate)
            {
                return _log.Count > 0 ? _log[^1] : string.Empty;
            }
        }
    }

    /// <summary>The log, oldest first (at most 40 lines).</summary>
    public IReadOnlyList<string> Log()
    {
        lock (_gate)
        {
            return [.. _log];
        }
    }

    /// <summary>Starts or stops picking jobs up. Never throws.</summary>
    public void SetWatching(bool on)
    {
        if (_disposed)
        {
            return;
        }

        _watching = on;
        if (on)
        {
            try
            {
                _store.Ensure();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Note($"the job folder could not be made: {ex.Message}");
            }
        }

        Note(on ? $"watching {_store.Outbox}" : "stopped");
        _timer.Change(on ? TimeSpan.Zero : Timeout.InfiniteTimeSpan, on ? ScanInterval : Timeout.InfiniteTimeSpan);
    }

    /// <summary>Looks at the outbox now rather than at the next tick (a job was just posted).</summary>
    public void Nudge()
    {
        if (_watching && !_disposed)
        {
            ThreadPool.QueueUserWorkItem(_ => Scan());
        }
    }

    /// <summary>
    /// Runs one claimed job and writes its result. Called on Revit's thread. Never throws:
    /// whatever happens, a result is written and the claim is released.
    /// </summary>
    public BridgeResult RunClaimed(UIApplication app, string claimedPath)
    {
        var started = BridgeResult.Timestamp(DateTime.Now);
        var job = JobStore.Read(claimedPath) ?? [];
        BridgeResult result;
        var problems = BridgeEnvelope.Problems(job);
        if (problems.Count > 0)
        {
            result = BridgeResult.Rejected(job, string.Join("; ", problems));
        }
        else if (BridgeRegistry.Get(BridgeEnvelope.Text(job, "command")) is not { } declared)
        {
            result = BridgeResult.Rejected(job, $"{BridgeEnvelope.Text(job, "command")} is not a command this build knows. It has: {string.Join(", ", BridgeRegistry.Known())}");
        }
        else if (_commands.Get(declared.Name) is not { } handler)
        {
            result = BridgeResult.Rejected(job, $"{declared.Name} is declared but not built yet");
        }
        else
        {
            result = Run(app, job, handler, started);
        }

        Finish(result, claimedPath);
        return result;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _watching = false;
        _timer.Dispose();
    }

#pragma warning disable CA1031 // A handler's failure becomes a failed result; it must never reach Revit or stop the next job.
    private static BridgeResult Run(UIApplication app, JsonObject job, IBridgeCommand handler, string started)
    {
        try
        {
            var answer = handler.Run(app, job);
            return BridgeResult.From(job, BridgeContract.StatusDone, answer, started, BridgeResult.Timestamp(DateTime.Now));
        }
        catch (Exception ex)
        {
            FileLog.Error($"Bridge job {BridgeEnvelope.Text(job, "jobId")} ({handler.Name}) failed", ex);
            return BridgeResult.From(job, BridgeContract.StatusFailed, null, started, BridgeResult.Timestamp(DateTime.Now), ex.Message);
        }
    }

    private void Finish(BridgeResult result, string claimedPath)
    {
        try
        {
            _store.WriteResult(result);
        }
        catch (Exception ex)
        {
            FileLog.Error($"Bridge: the result of {result.JobId} could not be written", ex);
            Note($"could not write the result: {ex.Message}");
        }

        JobStore.Finish(claimedPath);
        Note($"{(result.JobId.Length > 0 ? result.JobId : "?")} {(result.Command.Length > 0 ? result.Command : "?")} — {result.Status}");
    }

    /// <summary>One tick: claim the oldest job and queue it. Runs on a worker thread.</summary>
    private void Scan()
    {
        if (!_watching || _disposed || Interlocked.CompareExchange(ref _busy, 1, 0) != 0)
        {
            return;
        }

        try
        {
            string? claimed = null;
            foreach (var (_, path) in _store.Pending())
            {
                claimed = JobStore.Claim(path);
                if (claimed is not null)
                {
                    break;
                }
            }

            if (claimed is null)
            {
                Interlocked.Exchange(ref _busy, 0);
                return;
            }

            _ = RunQueuedAsync(claimed);
        }
        catch (Exception ex)
        {
            Interlocked.Exchange(ref _busy, 0);
            FileLog.Error("Bridge watcher failed", ex);
            Note($"watcher: {ex.Message}");
        }
    }

    private async Task RunQueuedAsync(string claimed)
    {
        try
        {
            await _dispatcher.RunAsync(app => RunClaimed(app, claimed)).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // Revit would not take the work (it is closing): release the claim so the job is
            // picked up next time rather than stranded as .running.
            FileLog.Error("Bridge: Revit did not run a claimed job", ex);
            Note($"Revit did not run {Path.GetFileName(claimed)}: {ex.Message}");
            Release(claimed);
        }
        finally
        {
            Interlocked.Exchange(ref _busy, 0);
        }
    }
#pragma warning restore CA1031

    private static void Release(string claimed)
    {
        if (!File.Exists(claimed))
        {
            return;
        }

        try
        {
            File.Move(claimed, claimed[..^BridgeContract.RunningSuffix.Length] + BridgeContract.JobSuffix);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            FileLog.Info($"Bridge: could not release {claimed}: {ex.Message}");
        }
    }

    private void Note(string text)
    {
        lock (_gate)
        {
            _log.Add($"{DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture)}  {text}");
            if (_log.Count > LogLimit)
            {
                _log.RemoveRange(0, _log.Count - LogLimit);
            }
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }
}
