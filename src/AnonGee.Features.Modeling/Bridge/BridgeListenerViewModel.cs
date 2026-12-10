using System.IO;
using System.Collections.ObjectModel;
using AnonGee.Core.Bridge;
using AnonGee.Core.Diagnostics;
using AnonGee.UI.Status;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnonGee.Features.Modeling.Bridge;

/// <summary>One row of the jobs grid.</summary>
/// <param name="JobId">The job id (a timestamp, so newest sorts first).</param>
/// <param name="Command">The command it asked for.</param>
/// <param name="Status">queued, running, done, failed or rejected.</param>
/// <param name="Summary">Its counts, "key=value" joined.</param>
public sealed record JobRow(string JobId, string Command, string Status, string Summary);

/// <summary>
/// Bridge Listener window: start and stop watching for jobs, and see each one as it arrives.
/// </summary>
/// <remarks>
/// Behaviour matches <c>Bridge Listener.pushbutton/script.py</c> (0.4.1): watching is on while
/// the window says so, closing the window stops it, and the grid shows the last 25 jobs. A
/// TaskDialog said what was true at the instant it opened, which is the wrong shape for a
/// thing whose job is to be watching, so this refreshes every second. The listing is read off
/// the UI thread; the model is never touched here.
/// </remarks>
public sealed partial class BridgeListenerViewModel : ObservableObject
{
    private const int JobLimit = 25;

    private readonly BridgeJobRunner _runner;
    private readonly BridgeServer _server;
    private int _refreshing;

    /// <summary>Creates the view model.</summary>
    public BridgeListenerViewModel(BridgeJobRunner runner, BridgeServer server)
    {
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
        _server = server ?? throw new ArgumentNullException(nameof(server));
        FolderText = runner.Store.Outbox;
        var ready = runner.Commands.Ready();
        var waiting = runner.Commands.NotBuilt();
        CommandsText = $"ready: {(ready.Count > 0 ? string.Join(", ", ready) : "none")}\nnot built yet: {(waiting.Count > 0 ? string.Join(", ", waiting) : "none")}";
        Apply();
    }

    /// <summary>The last jobs, newest first.</summary>
    public ObservableCollection<JobRow> Jobs { get; } = [];

    /// <summary>Where jobs are picked up from.</summary>
    public string FolderText { get; }

    /// <summary>Commands ready and not built.</summary>
    public string CommandsText { get; }

    /// <summary>"Watching for jobs" or "Stopped".</summary>
    [ObservableProperty]
    private string _stateText = string.Empty;

    /// <summary>The toggle's caption.</summary>
    [ObservableProperty]
    private string _toggleText = string.Empty;

    /// <summary>Where the HTTP routes are served, or why not.</summary>
    [ObservableProperty]
    private string _serverText = string.Empty;

    /// <summary>The last line of the log.</summary>
    [ObservableProperty]
    private string _lastText = string.Empty;

    /// <summary>Footer badge.</summary>
    [ObservableProperty]
    private StatusMessage _status = StatusMessage.Info("Start watching to run jobs from Excel.");

    /// <summary>Starts or stops picking jobs up.</summary>
    [RelayCommand]
    private void Toggle()
    {
        _runner.SetWatching(!_runner.IsWatching);
        Apply();
        RefreshCommand.Execute(null);
    }

    /// <summary>Tries to bind the HTTP port again (after whatever held it has gone).</summary>
    [RelayCommand]
    private void RetryServer()
    {
        _server.Start();
        Apply();
    }

    /// <summary>Re-reads the job folder. Called by the window's one-second timer.</summary>
    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (Interlocked.Exchange(ref _refreshing, 1) == 1)
        {
            return;
        }

        try
        {
            var store = _runner.Store;
            var recent = await Task.Run(() => store.Recent(JobLimit)).ConfigureAwait(true);
            Jobs.Clear();
            foreach (var job in recent)
            {
                Jobs.Add(new JobRow(job.JobId, job.Command, job.Status, string.Join("  ", job.Summary.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}={p.Value}"))));
            }

            Apply();
        }
#pragma warning disable CA1031 // Show every failure in the window; an exception escaping an async command would reach Revit.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Info($"Bridge Listener: refresh failed: {ex.Message}");
            LastText = $"refresh failed: {ex.Message}";
            Status = StatusMessage.Error("The job folder could not be read.");
        }
        finally
        {
            Interlocked.Exchange(ref _refreshing, 0);
        }
    }

    /// <summary>Stops watching: the window is closing, and nothing should run jobs nobody can see.</summary>
    public void Closing()
    {
        if (_runner.IsWatching)
        {
            _runner.SetWatching(false);
        }
    }

    private void Apply()
    {
        var watching = _runner.IsWatching;
        StateText = watching ? "Watching for jobs" : "Stopped";
        ToggleText = watching ? "Stop watching" : "Start watching";
        ServerText = _server.IsListening ? $"HTTP routes: {_server.State}" : $"HTTP routes: {_server.State}. Jobs written to the folder by pyRevit's routes still run here.";
        LastText = _runner.LastLine;
        Status = watching
            ? StatusMessage.Success($"Watching {BridgeContract.Outbox} every {BridgeJobRunner.ScanInterval.TotalSeconds:0.#} s.")
            : StatusMessage.Info("Stopped. Jobs wait in the folder until watching starts.");
    }
}
