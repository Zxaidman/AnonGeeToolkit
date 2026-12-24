using System.Collections.ObjectModel;
using System.Globalization;
using AnonGee.Core.ColumnWall;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Results;
using AnonGee.Core.Settings;
using AnonGee.Core.Text;
using AnonGee.Revit.Documents;
using AnonGee.UI.Dialogs;
using AnonGee.UI.Lists;
using AnonGee.UI.Status;
using AnonGee.UI.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnonGee.Features.Structural.ConvertColumn;

/// <summary>
/// Convert Column: Structural Column ↔ Structural Wall, both ways, with a pre-flight list of every
/// element's target type, blockers and losses, and nothing touched until the user confirms.
/// </summary>
/// <remarks>
/// Built on Convert Floor's pattern (3.3.0). Two group modes: Normal skips grouped elements;
/// Grouped elements only builds the new elements over the members of one group instance,
/// deletes nothing, opens an isolated 3D view and lists what is left to do in Edit Group until
/// Check groups finds it done.
/// </remarks>
public sealed partial class ConvertColumnViewModel : ObservableObject
{
    /// <summary>Settings key in <see cref="ISettingsStore"/>.</summary>
    public const string SettingsKey = "ConvertColumn";

    /// <summary>Settings key of the open guided group swaps.</summary>
    public const string GuideKey = "ConvertColumnGroupGuide";

    private const string ToolTitle = ColumnWallConverter.ToolTitle;

    private readonly IColumnWallConversionService _service;
    private readonly IDialogService _dialogs;
    private readonly ISettingsStore _settingsStore;
    private readonly ColumnWallSettings _settings;
    private readonly GroupGuideState _guide;
    private ColumnWallSelection? _selection;
    private IReadOnlyList<ColumnWallPlan> _plans = [];
    private bool _loading;

    /// <summary>Creates the view model with the last-used options and any open group swaps.</summary>
    public ConvertColumnViewModel(IColumnWallConversionService service, IDialogService dialogs, ISettingsStore settingsStore)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        _settingsStore = settingsStore ?? throw new ArgumentNullException(nameof(settingsStore));
        _settings = settingsStore.Load<ColumnWallSettings>(SettingsKey);
        _guide = settingsStore.Load<GroupGuideState>(GuideKey);
        _loading = true;
        GroupModeIndex = _settings.GroupMode == GroupMode.Guided ? 1 : 0;
        WallUsageIndex = _settings.WallUsage switch { WallUsage.Bearing => 0, WallUsage.Combined => 2, _ => 1 };
        WallTypeNamePattern = _settings.WallTypeNamePattern;
        ColumnTypeNamePattern = _settings.ColumnTypeNamePattern;
        MaxWallLengthRatio = Format(_settings.MaxWallLengthRatio);
        MinColumnRatio = _settings.MinColumnRatio is { } min ? Format(min) : string.Empty;
        CreateMissingTypes = _settings.CreateMissingTypes;
        MatchMaterial = _settings.MatchMaterial;
        BackupBeforeRun = _settings.BackupBeforeRun;
        SelectResultsAfterRun = _settings.SelectResultsAfterRun;
        _loading = false;
        Elements.CheckedChanged += (_, _) => NotifyRunCommands();
        RefreshGuideRows(null);
    }

    /// <summary>Window title.</summary>
    public string Title { get; } = ToolTitle;

    /// <summary>Group chip: skip anything inside a model group (the default).</summary>
    public bool IsGroupSkip
    {
        get => GroupModeIndex == 0;
        set { if (value) { GroupModeIndex = 0; } }
    }

    /// <summary>Group chip: work on one group instance and finish in Edit Group.</summary>
    public bool IsGroupGuided
    {
        get => GroupModeIndex == 1;
        set { if (value) { GroupModeIndex = 1; } }
    }

    /// <summary>Wall usage chip: Bearing.</summary>
    public bool IsUsageBearing
    {
        get => WallUsageIndex == 0;
        set { if (value) { WallUsageIndex = 0; } }
    }

    /// <summary>Wall usage chip: Shear (the default).</summary>
    public bool IsUsageShear
    {
        get => WallUsageIndex == 1;
        set { if (value) { WallUsageIndex = 1; } }
    }

    /// <summary>Wall usage chip: Structural combined.</summary>
    public bool IsUsageCombined
    {
        get => WallUsageIndex == 2;
        set { if (value) { WallUsageIndex = 2; } }
    }

    /// <summary>The red button names its result, for example "Convert 12 elements".</summary>
    public string ConvertText => Elements.CheckedCount switch
    {
        0 => "Convert",
        1 => "Convert 1 element",
        var n => $"Convert {n} elements",
    };

    /// <summary>Tokens the name patterns accept, for the tooltip.</summary>
    public string PatternHelp { get; } = $"Tokens: {ColumnWallTypes.TypeNameTokens}";

    /// <summary>Selected group mode.</summary>
    [ObservableProperty]
    private int _groupModeIndex;

    /// <summary>Selected wall usage.</summary>
    [ObservableProperty]
    private int _wallUsageIndex;

    /// <summary>Name pattern of created wall types.</summary>
    [ObservableProperty]
    private string _wallTypeNamePattern = string.Empty;

    /// <summary>Name pattern of created column types.</summary>
    [ObservableProperty]
    private string _columnTypeNamePattern = string.Empty;

    /// <summary>Walls up to this many times their thickness may become columns.</summary>
    [ObservableProperty]
    private string _maxWallLengthRatio = string.Empty;

    /// <summary>Optional: columns need at least this long-to-short ratio to become walls. Empty converts all.</summary>
    [ObservableProperty]
    private string _minColumnRatio = string.Empty;

    /// <summary>Create missing target types from the patterns.</summary>
    [ObservableProperty]
    private bool _createMissingTypes;

    /// <summary>Reuse only types of the same structural material.</summary>
    [ObservableProperty]
    private bool _matchMaterial;

    /// <summary>Copy the model file before the run.</summary>
    [ObservableProperty]
    private bool _backupBeforeRun;

    /// <summary>Select the new elements afterwards.</summary>
    [ObservableProperty]
    private bool _selectResultsAfterRun;

    /// <summary>Every column and wall with its plan; blocked ones start unticked.</summary>
    public CheckList<long> Elements { get; } = new();

    /// <summary>Open guided group swaps, with what is left to do.</summary>
    public ObservableCollection<string> GuideRows { get; } = [];

    /// <summary>True when guided group swaps are waiting for Edit Group.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckGroupsCommand), nameof(SelectOldCommand), nameof(SelectNewCommand))]
    private bool _hasGuide;

    /// <summary>"12 elements (3 other selections ignored)".</summary>
    [ObservableProperty]
    private string _selectionText = "Nothing selected yet.";

    /// <summary>Footer badge.</summary>
    [ObservableProperty]
    private StatusMessage _status = StatusMessage.Info("Select the structural columns and walls to convert.");

    /// <summary>True while a call into Revit is running.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SelectCommand), nameof(ReportOnlyCommand), nameof(ConvertCommand), nameof(CheckGroupsCommand), nameof(SelectOldCommand), nameof(SelectNewCommand))]
    private bool _isBusy;

    private bool CanSelect() => !IsBusy;

    /// <summary>Reads the selection (or asks for a pick) and plans every element.</summary>
    [RelayCommand(CanExecute = nameof(CanSelect))]
    private async Task SelectAsync()
    {
        await GuardAsync("selection", async () =>
        {
            Status = StatusMessage.Info("Select structural columns and walls in the model, then Finish...");
            var selection = await _service.SelectAsync().ConfigureAwait(true);
            if (selection is null)
            {
                Status = StatusMessage.Info("Nothing selected.");
                return;
            }

            if (selection.ElementIds.Count == 0)
            {
                Status = StatusMessage.Error($"None of the {Plural.Of(selection.Ignored, "selected element")} is a structural column or a basic wall.");
                return;
            }

            _selection = selection;
            SelectionText = Plural.Of(selection.ElementIds.Count, "column or wall", "columns and walls")
                + (selection.Ignored > 0 ? $" ({Plural.Of(selection.Ignored, "other selection")} ignored)" : string.Empty);
            await ReplanAsync().ConfigureAwait(true);
        }).ConfigureAwait(true);
    }

    private bool CanRun() => !IsBusy && Elements.CheckedCount > 0;

    /// <summary>Shows what Convert would do, without changing the model.</summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private void ReportOnly()
    {
        var todo = Runnable();
        if (todo.Count == 0)
        {
            return;
        }

        var report = new RunReport(ToolTitle) { Headline = $"Dry run: {Plural.Of(todo.Count, "element")} would be converted. Nothing was changed.", Outcome = RunOutcome.NothingToDo };
        foreach (var plan in todo)
        {
            report.Detail(string.Create(CultureInfo.InvariantCulture,
                $"{plan.Id}  {plan.Kind.ShortName()} '{plan.SourceTypeName}' → {plan.Kind.Opposite().ShortName()} '{plan.TargetTypeName}'  |  planned: {Join(plan.Infos)}  |  to check: {Join(plan.Warnings)}"));
        }

        _dialogs.ShowReport(report);
    }

    /// <summary>Converts the ticked, unblocked elements after confirming.</summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task ConvertAsync()
    {
        if (_selection is not { } selection)
        {
            return;
        }

        var todo = Runnable();
        if (todo.Count == 0)
        {
            return;
        }

        var settings = Settings();
        var guided = settings.GroupMode == GroupMode.Guided;
        var message = guided
            ? $"{Plural.Of(todo.Count, "new element")} will be built over the group's members. Nothing is deleted or regrouped: you finish in Edit Group, guided by a 3D view and the steps in the report.\n\nProceed?"
            : $"{Plural.Of(todo.Count, "element")} will be rebuilt in the other category and the originals deleted. Each new element gets a new id."
              + (settings.BackupBeforeRun ? " A backup copy of the model file is saved first." : " No backup copy is made (Options).")
              + (todo.Any(p => p.Warnings.Count > 0) ? $"\n\n{todo.Count(p => p.Warnings.Count > 0)} of them have points to check afterwards (marked [!])." : string.Empty)
              + "\n\nProceed? One Ctrl+Z undoes the whole run.";
        if (!_dialogs.ConfirmWarning(ToolTitle, message))
        {
            return;
        }

        await GuardAsync("run", async () =>
        {
            Status = StatusMessage.Info($"Converting {Plural.Of(todo.Count, "element")}...");
            var outcome = await _service.ConvertAsync(selection.Document, todo.Select(p => p.Id).ToList(), settings).ConfigureAwait(true);
            if (outcome.Guided.Count > 0)
            {
                _guide.Entries.AddRange(outcome.Guided);
                _settingsStore.Save(GuideKey, _guide);
                RefreshGuideRows(null);
            }

            _dialogs.ShowReport(outcome.Report);
            Forget(null);
            Status = outcome.Converted == outcome.Attempted
                ? StatusMessage.Success(guided ? $"Built {Plural.Of(outcome.Converted, "element")}; finish in Edit Group." : $"Converted {Plural.Of(outcome.Converted, "element")}.")
                : StatusMessage.Error($"Converted {outcome.Converted} of {Plural.Of(outcome.Attempted, "element")}; see the report.");
        }).ConfigureAwait(true);
    }

    private bool CanUseGuide() => !IsBusy && HasGuide;

    /// <summary>Reads back each open group swap of the active model; offers to delete the 3D view once all are done.</summary>
    [RelayCommand(CanExecute = nameof(CanUseGuide))]
    private async Task CheckGroupsAsync()
    {
        await GuardAsync("group check", async () =>
        {
            if (await ActiveEntriesAsync().ConfigureAwait(true) is not { } active)
            {
                return;
            }

            var statuses = await _service.CheckGuidedAsync(active.Document, active.Entries).ConfigureAwait(true);
            var done = statuses.Where(s => s.IsDone).Select(s => s.Entry).ToHashSet();
            var open = statuses.Where(s => !s.IsDone).ToList();
            var views = active.Entries.Select(e => e.ViewUniqueId).OfType<string>().Distinct(StringComparer.Ordinal).ToList();

            // Views whose every entry is done can go.
            var finishedViews = views.Where(v => active.Entries.Where(e => e.ViewUniqueId == v).All(done.Contains)).ToList();
            _guide.Entries.RemoveAll(done.Contains);
            _settingsStore.Save(GuideKey, _guide);
            RefreshGuideRows(open);

            if (open.Count > 0)
            {
                _dialogs.Alert(ToolTitle, $"{Plural.Of(open.Count, "swap")} not finished yet:\n\n"
                    + string.Join("\n", open.Take(15).Select(s => $"  {s.Entry.Label}: {s.Todo}")), MessageKind.Warning);
                Status = StatusMessage.Error($"{Plural.Of(open.Count, "group swap")} still open.");
            }
            else
            {
                Status = StatusMessage.Success("Every group swap is finished.");
            }

            foreach (var view in finishedViews)
            {
                if (_dialogs.Confirm(ToolTitle, "Every swap shown in the guide 3D view is finished. Delete that view?", "Delete view"))
                {
                    await _service.DeleteGuideViewAsync(active.Document, view).ConfigureAwait(true);
                }
            }
        }).ConfigureAwait(true);
    }

    /// <summary>Selects the old members of the open group swaps in Revit.</summary>
    [RelayCommand(CanExecute = nameof(CanUseGuide))]
    private Task SelectOldAsync() => SelectGuidedAsync(e => e.OldUniqueId, "old members (delete these in Edit Group)");

    /// <summary>Selects the new elements of the open group swaps in Revit.</summary>
    [RelayCommand(CanExecute = nameof(CanUseGuide))]
    private Task SelectNewAsync() => SelectGuidedAsync(e => e.NewUniqueId, "new elements (Add these in Edit Group)");

    partial void OnGroupModeIndexChanged(int value)
    {
        OnPropertyChanged(nameof(IsGroupSkip));
        OnPropertyChanged(nameof(IsGroupGuided));
        OnOptionChanged();
    }

    partial void OnWallUsageIndexChanged(int value)
    {
        OnPropertyChanged(nameof(IsUsageBearing));
        OnPropertyChanged(nameof(IsUsageShear));
        OnPropertyChanged(nameof(IsUsageCombined));
        OnOptionChanged(replan: false);
    }

    partial void OnWallTypeNamePatternChanged(string value) => OnOptionChanged();

    partial void OnColumnTypeNamePatternChanged(string value) => OnOptionChanged();

    partial void OnMaxWallLengthRatioChanged(string value) => OnOptionChanged();

    partial void OnMinColumnRatioChanged(string value) => OnOptionChanged();

    partial void OnCreateMissingTypesChanged(bool value) => OnOptionChanged();

    partial void OnMatchMaterialChanged(bool value) => OnOptionChanged();

    partial void OnBackupBeforeRunChanged(bool value) => OnOptionChanged(replan: false);

    partial void OnSelectResultsAfterRunChanged(bool value) => OnOptionChanged(replan: false);

    /// <summary>Saves the options and plans the list again, since blockers and target types depend on them.</summary>
    private async void OnOptionChanged(bool replan = true)
    {
        if (_loading)
        {
            return;
        }

        _settingsStore.Save(SettingsKey, Settings());
        if (!replan || _selection is null || IsBusy)
        {
            return;
        }

        await GuardAsync("re-planning", ReplanAsync).ConfigureAwait(true);
    }

    /// <summary>The options as set in the window; a ratio that does not parse keeps its last value.</summary>
    private ColumnWallSettings Settings()
    {
        _settings.GroupMode = GroupModeIndex == 1 ? GroupMode.Guided : GroupMode.Skip;
        _settings.WallUsage = WallUsageIndex switch { 0 => WallUsage.Bearing, 2 => WallUsage.Combined, _ => WallUsage.Shear };
        _settings.WallTypeNamePattern = WallTypeNamePattern;
        _settings.ColumnTypeNamePattern = ColumnTypeNamePattern;
        if (Parse(MaxWallLengthRatio) is { } max)
        {
            _settings.MaxWallLengthRatio = max;
        }

        _settings.MinColumnRatio = Parse(MinColumnRatio);
        _settings.CreateMissingTypes = CreateMissingTypes;
        _settings.MatchMaterial = MatchMaterial;
        _settings.BackupBeforeRun = BackupBeforeRun;
        _settings.SelectResultsAfterRun = SelectResultsAfterRun;
        return _settings;
    }

    private async Task ReplanAsync()
    {
        var selection = _selection!;
        Status = StatusMessage.Info("Analysing columns and walls...");
        _plans = await _service.PlanAsync(selection.Document, selection.ElementIds, Settings()).ConfigureAwait(true);
        Elements.Reset(_plans.Select(p => new SelectableItem<long>(p.Id, p.Label, p.Detail, isChecked: !p.IsBlocked)), keepOrder: true);
        var blocked = _plans.Count(p => p.IsBlocked);
        var lossy = _plans.Count(p => !p.IsBlocked && p.Warnings.Count > 0);
        Status = StatusMessage.Info($"{Plural.Of(_plans.Count - blocked, "element")} ready"
            + (lossy > 0 ? $", {lossy} to check [!]" : string.Empty)
            + (blocked > 0 ? $", {blocked} skipped" : string.Empty)
            + ". Untick anything you do not want.");
        NotifyRunCommands();
    }

    /// <summary>The ticked plans that can run; ticked blocked ones are dropped with a message.</summary>
    private List<ColumnWallPlan> Runnable()
    {
        var ticked = Elements.CheckedValues.ToHashSet();
        var picked = _plans.Where(p => ticked.Contains(p.Id)).ToList();
        var blocked = picked.Where(p => p.IsBlocked).ToList();
        if (blocked.Count > 0)
        {
            _dialogs.Alert(ToolTitle,
                $"{Plural.Of(blocked.Count, "skipped element")} dropped from the run:\n\n{string.Join("\n", blocked.Take(10).Select(p => $"{p.Label}  |  {p.Detail}"))}");
        }

        var todo = picked.Where(p => !p.IsBlocked).ToList();
        if (todo.Count == 0)
        {
            Status = StatusMessage.Error("Nothing to convert: tick at least one element that is not skipped.");
        }

        return todo;
    }

    private async Task SelectGuidedAsync(Func<GroupGuideEntry, string> pick, string what)
    {
        await GuardAsync("selection", async () =>
        {
            if (await ActiveEntriesAsync().ConfigureAwait(true) is not { } active)
            {
                return;
            }

            await _service.SelectGuidedAsync(active.Document, active.Entries.Select(pick).ToList()).ConfigureAwait(true);
            Status = StatusMessage.Info($"Selected the {what}.");
        }).ConfigureAwait(true);
    }

    /// <summary>The open entries of the active model, or null (with a status) when it has none.</summary>
    private async Task<(DocumentKey Document, List<GroupGuideEntry> Entries)?> ActiveEntriesAsync()
    {
        if (await _service.ActiveDocumentAsync().ConfigureAwait(true) is not { } document)
        {
            Status = StatusMessage.Error("Open the model the group swaps were made in.");
            return null;
        }

        var entries = _guide.Entries.Where(e => e.DocumentTitle == document.Title && e.DocumentPath == document.PathName).ToList();
        if (entries.Count == 0)
        {
            Status = StatusMessage.Info($"No open group swaps in '{document.Title}'.");
            return null;
        }

        return (document, entries);
    }

    private void RefreshGuideRows(IReadOnlyList<GroupGuideStatus>? statuses)
    {
        GuideRows.Clear();
        foreach (var entry in _guide.Entries)
        {
            var todo = statuses?.FirstOrDefault(s => s.Entry == entry)?.Todo ?? "delete old, Add new in Edit Group";
            GuideRows.Add($"{entry.DocumentTitle} · '{entry.GroupTypeName}' · {entry.Label}: {todo}");
        }

        HasGuide = _guide.Entries.Count > 0;
    }

    /// <summary>Runs <paramref name="work"/> busy, showing every failure in the window: an exception escaping a command would reach Revit.</summary>
    private async Task GuardAsync(string what, Func<Task> work)
    {
        IsBusy = true;
        try
        {
            await work().ConfigureAwait(true);
        }
        catch (ModelChangedException ex)
        {
            Forget(ex.Message);
        }
#pragma warning disable CA1031 // Show every failure in the window.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"{ToolTitle}: {what} failed", ex);
            Status = StatusMessage.Error(what == "run" ? $"Run stopped: {ex.Message}" : ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void Forget(string? message)
    {
        _selection = null;
        _plans = [];
        Elements.Reset([]);
        SelectionText = "Nothing selected yet.";
        if (message is not null)
        {
            Status = StatusMessage.Error(message.Replace("The list has been refreshed; check it", "Select the elements again", StringComparison.Ordinal));
        }
    }

    private void NotifyRunCommands()
    {
        ReportOnlyCommand.NotifyCanExecuteChanged();
        ConvertCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(ConvertText));
    }

    private static double? Parse(string? text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && value > 0 ? value : null;

    private static string Format(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    private static string Join(IReadOnlyList<string> items) => items.Count == 0 ? "-" : string.Join("; ", items);
}
