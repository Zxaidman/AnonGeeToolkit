using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Filters;
using AnonGee.Core.Text;
using AnonGee.UI.Status;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnonGee.Features.Filters.FilterViewManager;

/// <summary>
/// The dockable pane: every saved rule as a button; pressing one isolates it in the active
/// view, as Apply does in the window. It reads the same store files the window writes.
/// </summary>
public sealed partial class FilterViewPaneViewModel : ObservableObject
{
    private readonly IFilterViewRepository _repository;
    private readonly FilterRuleStore _store;
    private readonly FilterViewLog _log;
    private List<FilterRule> _rules = [];
    private string? _projectPath;

    /// <summary>Creates the pane's view model and reads the workstation and shared rules.</summary>
    public FilterViewPaneViewModel(IFilterViewRepository repository, FilterRuleStore store, FilterViewLog log)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        Reload();
    }

    /// <summary>The rules the search lets through, in saved order.</summary>
    public ObservableCollection<FilterRule> Shown { get; } = [];

    /// <summary>Narrows the buttons by name.</summary>
    [ObservableProperty]
    private string _search = string.Empty;

    /// <summary>The status line.</summary>
    [ObservableProperty]
    private StatusMessage _status = StatusMessage.Info(string.Empty);

    /// <summary>Docked at an edge (or narrow): the rules stack and scroll down.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ChipOrientation), nameof(ChipMargin), nameof(ChipAlignment), nameof(ChipMaxWidth), nameof(StatusWrapping))]
    private bool _isVertical;

    /// <summary>Which way the buttons run.</summary>
    public Orientation ChipOrientation => IsVertical ? Orientation.Vertical : Orientation.Horizontal;

    /// <summary>Space after each button.</summary>
    public Thickness ChipMargin => IsVertical ? new Thickness(0, 0, 0, 4) : new Thickness(0, 0, 6, 0);

    /// <summary>Buttons fill a column, and sit at their own width in a strip.</summary>
    public HorizontalAlignment ChipAlignment => IsVertical ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;

    /// <summary>A strip keeps long names from taking the whole width.</summary>
    public double ChipMaxWidth => IsVertical ? double.PositiveInfinity : PaneLayout.ChipMaxWidth;

    /// <summary>A column wraps the status; a strip has no height for a second line.</summary>
    public TextWrapping StatusWrapping => IsVertical ? TextWrapping.Wrap : TextWrapping.NoWrap;

    /// <summary>Re-reads the stores, learning the active model's project store on the way.</summary>
    [RelayCommand]
    private async Task RefreshAsync()
    {
        try
        {
            _projectPath = await _repository.ActiveProjectPathAsync().ConfigureAwait(true);
        }
#pragma warning disable CA1031 // A pane button must never take Revit down; the reason goes in the status line.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error("Filter Views pane: refresh failed", ex);
            Status = StatusMessage.Error(ex.Message);
            return;
        }

        Reload();
    }

    /// <summary>Isolates <paramref name="rule"/> in the active view.</summary>
    [RelayCommand]
    private async Task PressAsync(FilterRule? rule)
    {
        if (rule is null)
        {
            return;
        }

        Status = StatusMessage.Info($"isolating {rule.Name}...");
        try
        {
            await LearnProjectAsync().ConfigureAwait(true);
            var outcome = await _repository.IsolateAsync(null, rule).ConfigureAwait(true);
            if (outcome.Message.Length > 0)
            {
                _log.Record("PANEL", $"{rule.Name}: {outcome.Message}");
                Status = StatusMessage.Error($"{rule.Name}: {outcome.Message}");
                return;
            }

            var hidden = MatchGap.Describe(outcome.Count, outcome.InModel);
            if (hidden.Length > 0)
            {
                _log.Record("PANEL", hidden);
                Status = StatusMessage.Error($"{rule.Name}: {outcome.Count} of {outcome.InModel} isolated -- the view hides the rest. "
                    + "Press Diagnostics in the window for which and why.");
                return;
            }

            _log.Record("PANEL", $"{rule.Name}: isolated {outcome.Count}");
            Status = StatusMessage.Success($"{rule.Name}: {Plural.Of(outcome.Count, "element")} isolated{(outcome.Replaced ? ", replacing what was shown" : string.Empty)}");
        }
#pragma warning disable CA1031
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"Filter Views pane: pressing {rule.Name} failed", ex);
            _log.Record("PANEL", $"pressing {rule.Name} failed: {ex.Message}");
            Status = StatusMessage.Error(ex.Message);
        }
    }

    /// <summary>Puts the active view back.</summary>
    [RelayCommand]
    private async Task ClearAsync()
    {
        try
        {
            var (ok, message) = await _repository.ClearAsync(null).ConfigureAwait(true);
            Status = ok
                ? StatusMessage.Success(message.Length > 0 ? message : "the view is back to normal")
                : StatusMessage.Error(message.Length > 0 ? message : "the view could not be cleared");
        }
#pragma warning disable CA1031
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error("Filter Views pane: clear failed", ex);
            Status = StatusMessage.Error(ex.Message);
        }
    }

    partial void OnSearchChanged(string value) => Paint();

    // A pane has no document of its own: each press is how it learns where the active model
    // keeps its rules, and a different model means a different list.
    private async Task LearnProjectAsync()
    {
        var path = await _repository.ActiveProjectPathAsync().ConfigureAwait(true);
        if (!string.Equals(path, _projectPath, StringComparison.Ordinal))
        {
            _projectPath = path;
            Reload();
        }
    }

    private void Reload()
    {
        try
        {
            _rules = _store.LoadAll(_projectPath, _store.SharedPath()).ToList();
        }
#pragma warning disable CA1031 // Unreadable stores load as empty; this catches what is left (a bad settings path).
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error("Filter Views pane: the rules could not be read", ex);
            Status = StatusMessage.Error($"the rules could not be read: {ex.Message}");
            return;
        }

        Paint();
    }

    private void Paint()
    {
        var needle = FilterNames.Key(Search);
        var shown = _rules.Where(r => needle.Length == 0 || FilterNames.Key(r.Name).Contains(needle, StringComparison.Ordinal)).ToList();
        Shown.Clear();
        foreach (var rule in shown)
        {
            Shown.Add(rule);
        }

        if (shown.Count > 0)
        {
            var of = shown.Count != _rules.Count ? $" of {_rules.Count}" : string.Empty;
            Status = StatusMessage.Info($"{Plural.Of(shown.Count, "rule")}{of}. Press one to isolate it in the active view.");
        }
        else
        {
            Status = StatusMessage.Info(_rules.Count > 0
                ? $"No rule matches that search. {_rules.Count} saved in all."
                : "No saved rules yet. Build one in Filter View Manager.");
        }
    }
}
