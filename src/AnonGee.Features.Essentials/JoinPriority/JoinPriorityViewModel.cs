using System.Collections.ObjectModel;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Joins;
using AnonGee.Core.Settings;
using AnonGee.Core.Text;
using AnonGee.Revit.Documents;
using AnonGee.UI.Status;
using AnonGee.UI.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnonGee.Features.Essentials.JoinPriority;

/// <summary>
/// Join Priority window: order the categories (top cuts everything below it), optionally
/// auto-join overlapping elements and refresh edge-to-edge joins, then apply.
/// </summary>
/// <remarks>
/// Behaviour matches <c>Modify.stack/JoinPriority.pushbutton</c> (1.2.0). Ticking auto-join runs
/// the overlap search once (cached until the selection is reloaded) and appends the overlapping
/// elements' categories to the list; unticking removes the ones it added. The order and both
/// options are remembered.
/// </remarks>
public sealed partial class JoinPriorityViewModel : ObservableObject
{
    /// <summary>Window title and report title.</summary>
    public const string Title = "Join Priority";

    private readonly IJoinPriorityRepository _repository;
    private readonly IDialogService _dialogs;
    private readonly ISettingsStore _settings;
    private readonly List<string> _overlapAdded = [];
    private JoinSelection? _selection;
    private OverlapScan? _overlaps;
    private bool _syncingAutoJoin;

    /// <summary>Creates the view model and restores the remembered options. Call <see cref="LoadCommand"/> to fill it.</summary>
    public JoinPriorityViewModel(IJoinPriorityRepository repository, IDialogService dialogs, ISettingsStore settings)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        var saved = _settings.Load<JoinPrioritySettings>(JoinPrioritySettings.Key);
        _refreshEdges = saved.RefreshEdges;
        _syncingAutoJoin = true;
        AutoJoin = saved.AutoJoin;
        _syncingAutoJoin = false;
        Categories.CollectionChanged += (_, _) =>
        {
            MoveUpCommand.NotifyCanExecuteChanged();
            MoveDownCommand.NotifyCanExecuteChanged();
        };
    }

    /// <summary>Category names, top first. The top one cuts everything below it.</summary>
    public ObservableCollection<string> Categories { get; } = [];

    /// <summary>Index of the highlighted category (-1 for none).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(MoveUpCommand), nameof(MoveDownCommand))]
    private int _selectedIndex = -1;

    /// <summary>Auto-join model elements that overlap the selection but are not joined yet.</summary>
    [ObservableProperty]
    private bool _autoJoin;

    /// <summary>Unjoin and rejoin joins whose elements only meet edge to edge, so the joined-edge linework shows again.</summary>
    [ObservableProperty]
    private bool _refreshEdges;

    /// <summary>"12 elements · 30 joins" once loaded.</summary>
    [ObservableProperty]
    private string _subtitle = string.Empty;

    /// <summary>Footer badge.</summary>
    [ObservableProperty]
    private StatusMessage _status = StatusMessage.Info("Loading the selection...");

    /// <summary>True while a call into Revit is running.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand), nameof(LoadCommand))]
    private bool _isBusy;

    /// <summary>Reads the current selection (or asks for a pick) and lists its categories.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task LoadAsync() => RunBusyAsync("loading failed", () => ReloadAsync(null));

    private bool IsIdle() => !IsBusy;

    private bool CanMoveUp() => SelectedIndex > 0;

    private bool CanMoveDown() => SelectedIndex >= 0 && SelectedIndex < Categories.Count - 1;

    /// <summary>Moves the highlighted category one place up.</summary>
    [RelayCommand(CanExecute = nameof(CanMoveUp))]
    private void MoveUp() => Move(-1);

    /// <summary>Moves the highlighted category one place down.</summary>
    [RelayCommand(CanExecute = nameof(CanMoveDown))]
    private void MoveDown() => Move(+1);

    private bool CanApply() => !IsBusy && _selection is not null && Categories.Count > 0;

    /// <summary>Saves the options, then joins, refreshes and reorders in one Undo step.</summary>
    [RelayCommand(CanExecute = nameof(CanApply))]
    private Task ApplyAsync() => RunBusyAsync("failed", async () =>
    {
        var selection = _selection!;
        var order = Categories.ToList();
        _settings.Save(JoinPrioritySettings.Key, new JoinPrioritySettings { CategoryOrder = order, AutoJoin = AutoJoin, RefreshEdges = RefreshEdges });

        var candidates = AutoJoin && _overlaps is not null ? _overlaps.Candidates : [];
        var request = new JoinPriorityRequest(order, candidates, RefreshEdges) { AutoJoin = AutoJoin };
        Status = StatusMessage.Info("Applying join priority...");
        JoinPriorityOutcome outcome;
        try
        {
            outcome = await _repository.ApplyAsync(selection.Document, selection.ElementIds, request).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            Status = StatusMessage.Info("Cancelled. Nothing was changed.");
            return;
        }

        outcome.Detect = AutoJoin ? _overlaps?.DetectTime ?? TimeSpan.Zero : TimeSpan.Zero;
        _dialogs.ShowReport(outcome.ToReport(Title));
        var summary = $"Switched {outcome.Switched}, already correct {outcome.AlreadyCorrect}";
        Status = outcome.Failures.Count == 0
            ? StatusMessage.Success(summary + ".")
            : StatusMessage.Error($"{summary}; {Plural.Of(outcome.Failures.Count, "pair")} failed.");

        // New joins change what overlaps: read the same elements again, keeping the result line.
        var result = Status;
        await ReloadAsync(selection.ElementIds).ConfigureAwait(true);
        if (_selection is not null && Categories.Count > 0)
        {
            Status = result;
        }
    });

    partial void OnAutoJoinChanged(bool value)
    {
        if (!_syncingAutoJoin && _selection is not null)
        {
            _ = RunBusyAsync("overlap search failed", () => ToggleOverlapsAsync(value));
        }
    }

    private async Task ToggleOverlapsAsync(bool on)
    {
        if (!on)
        {
            foreach (var name in _overlapAdded)
            {
                Categories.Remove(name);
            }

            _overlapAdded.Clear();
            Status = StatusMessage.Info(ReadyText());
            return;
        }

        if (_overlaps is null && _selection is not null)
        {
            Status = StatusMessage.Info("Looking for overlapping elements...");
            try
            {
                _overlaps = await _repository.DetectOverlapsAsync(_selection.Document, _selection.ElementIds).ConfigureAwait(true);
            }
            catch
            {
                SetAutoJoinQuietly(false);
                throw;
            }
        }

        _overlapAdded.Clear();
        foreach (var name in JoinPriorityOrder.Additions(Categories, _overlaps?.Categories ?? []))
        {
            Categories.Add(name); // Appended at the bottom.
            _overlapAdded.Add(name);
        }

        Status = StatusMessage.Info($"{ReadyText()} {Plural.Of(_overlaps?.Candidates.Count ?? 0, "overlapping pair")} to join.");
    }

    private async Task ReloadAsync(IReadOnlyList<long>? elementIds)
    {
        var previousOrder = Categories.Count > 0 ? Categories.ToList() : _settings.Load<JoinPrioritySettings>(JoinPrioritySettings.Key).CategoryOrder;
        var selection = await _repository.LoadAsync(elementIds).ConfigureAwait(true);
        _overlaps = null;
        _overlapAdded.Clear();
        Categories.Clear();
        _selection = selection;
        ApplyCommand.NotifyCanExecuteChanged();
        if (selection is null)
        {
            Subtitle = string.Empty;
            Status = StatusMessage.Error("Nothing selected. Select elements in the model, then click Use Revit selection.");
            return;
        }

        Subtitle = $"{Plural.Of(selection.ElementIds.Count, "element")} · {Plural.Of(selection.Joins, "join")}";
        foreach (var name in JoinPriorityOrder.Initial(previousOrder, selection.Categories))
        {
            Categories.Add(name);
        }

        SelectedIndex = Categories.Count > 0 ? 0 : -1;
        ApplyCommand.NotifyCanExecuteChanged();
        if (Categories.Count == 0)
        {
            Status = StatusMessage.Error("No categorized elements in the selection.");
            return;
        }

        Status = StatusMessage.Info(ReadyText());
        if (AutoJoin)
        {
            await ToggleOverlapsAsync(true).ConfigureAwait(true);
        }
    }

    private string ReadyText() =>
        _selection is null ? string.Empty : $"{Plural.Of(Categories.Count, "category", "categories")}, top cuts everything below.";

    private void Move(int delta)
    {
        var from = SelectedIndex;
        var to = from + delta;
        if (from < 0 || to < 0 || to >= Categories.Count)
        {
            return;
        }

        Categories.Move(from, to);
        SelectedIndex = to;
    }

    private void SetAutoJoinQuietly(bool value)
    {
        _syncingAutoJoin = true;
        AutoJoin = value;
        _syncingAutoJoin = false;
    }

    private async Task RunBusyAsync(string failure, Func<Task> work)
    {
        IsBusy = true;
        try
        {
            await work().ConfigureAwait(true);
        }
        catch (ModelChangedException)
        {
            // Element ids mean nothing in another model: drop them rather than pick again unasked.
            _selection = null;
            _overlaps = null;
            _overlapAdded.Clear();
            Categories.Clear();
            Subtitle = string.Empty;
            ApplyCommand.NotifyCanExecuteChanged();
            Status = StatusMessage.Error("The active model changed. Select elements in it, then click Use Revit selection.");
        }
#pragma warning disable CA1031 // Show every failure in the window; an exception escaping an async command would reach Revit.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"{Title}: {failure}", ex);
            Status = StatusMessage.Error(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }
}
