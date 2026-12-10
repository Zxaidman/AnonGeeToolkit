using System.Globalization;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Results;
using AnonGee.Core.Settings;
using AnonGee.Core.Slabs;
using AnonGee.Core.Text;
using AnonGee.Revit.Documents;
using AnonGee.UI.Lists;
using AnonGee.UI.Status;
using AnonGee.UI.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnonGee.Features.Structural.ConvertFloor;

/// <summary>
/// Convert Floor: Structural Floor ↔ Foundation Slab, with a pre-flight list of every slab's
/// target type, blockers and losses, and nothing touched until the user confirms.
/// </summary>
/// <remarks>
/// Ported from Convert Slab 1.4.1. The pyRevit flow (checklist, "Convert / Report only" switch,
/// loss confirmation, output table) becomes one modeless window: the list is the checklist,
/// Report Only and Convert are its buttons, and the result is a report dialog. Options that were
/// in <c>slab_convert_config.json</c> are remembered in the AnonGee settings folder; the
/// prefix/suffix rules of the naming convention are edited there.
/// </remarks>
public sealed partial class ConvertFloorViewModel : ObservableObject
{
    /// <summary>Settings key in <see cref="ISettingsStore"/>.</summary>
    public const string SettingsKey = "ConvertFloor";

    private const string ToolTitle = "Convert Floor";

    private readonly ISlabConversionService _service;
    private readonly IDialogService _dialogs;
    private readonly ISettingsStore _settingsStore;
    private readonly SlabConvertSettings _settings;
    private SlabSelection? _selection;
    private IReadOnlyList<SlabConversionPlan> _plans = [];
    private bool _loading;

    /// <summary>Creates the view model with the last-used options.</summary>
    public ConvertFloorViewModel(ISlabConversionService service, IDialogService dialogs, ISettingsStore settingsStore)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        _settingsStore = settingsStore ?? throw new ArgumentNullException(nameof(settingsStore));
        _settings = settingsStore.Load<SlabConvertSettings>(SettingsKey);
        _loading = true;
        TypeNameModeIndex = _settings.TypeNameMode == TypeNameMode.Convention ? 1 : 0;
        GroupsEnabled = _settings.GroupsEnabled;
        AllowSplittingGroups = _settings.AllowSplittingGroups;
        CreateMissingTypes = _settings.CreateMissingTypes;
        SelectResultsAfterRun = _settings.SelectResultsAfterRun;
        _loading = false;
        Slabs.CheckedChanged += (_, _) => NotifyRunCommands();
    }

    /// <summary>Window title.</summary>
    public string Title { get; } = ToolTitle;

    /// <summary>Type naming choices.</summary>
    public IReadOnlyList<string> TypeNameModeOptions { get; } =
    [
        "Same name as the source type (reuse or create)",
        "Naming convention, then identical layers, then thickness",
    ];

    /// <summary>Selected naming mode.</summary>
    [ObservableProperty]
    private int _typeNameModeIndex;

    /// <summary>Convert slabs inside model groups (ungroup, convert, regroup).</summary>
    [ObservableProperty]
    private bool _groupsEnabled;

    /// <summary>Allow converting inside a group type placed more than once (the group type splits).</summary>
    [ObservableProperty]
    private bool _allowSplittingGroups;

    /// <summary>Create a missing target type from a seed type.</summary>
    [ObservableProperty]
    private bool _createMissingTypes;

    /// <summary>Select the new slabs afterwards.</summary>
    [ObservableProperty]
    private bool _selectResultsAfterRun;

    /// <summary>Every slab with its plan; blocked ones start unticked.</summary>
    public CheckList<long> Slabs { get; } = new();

    /// <summary>"12 slabs (3 non-slab selections ignored)".</summary>
    [ObservableProperty]
    private string _selectionText = "Nothing selected yet.";

    /// <summary>Footer badge.</summary>
    [ObservableProperty]
    private StatusMessage _status = StatusMessage.Info("Select the floors and foundation slabs to convert.");

    /// <summary>True while a call into Revit is running.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SelectCommand), nameof(ReportOnlyCommand), nameof(ConvertCommand))]
    private bool _isBusy;

    private bool CanSelect() => !IsBusy;

    /// <summary>Reads the selection (or asks for a pick) and plans every slab.</summary>
    [RelayCommand(CanExecute = nameof(CanSelect))]
    private async Task SelectAsync()
    {
        IsBusy = true;
        Status = StatusMessage.Info("Select the floors and foundation slabs in the model, then Finish...");
        try
        {
            var selection = await _service.SelectAsync().ConfigureAwait(true);
            if (selection is null)
            {
                Status = StatusMessage.Info("Nothing selected.");
                return;
            }

            if (selection.SlabIds.Count == 0)
            {
                Status = StatusMessage.Error(
                    $"None of the {Plural.Of(selection.Ignored, "selected element")} is a sketch-based structural floor or foundation slab. "
                    + "Isolated footings and wall foundations are family or host based and are out of scope.");
                return;
            }

            _selection = selection;
            SelectionText = Plural.Of(selection.SlabIds.Count, "slab")
                + (selection.Ignored > 0 ? $" ({Plural.Of(selection.Ignored, "non-slab selection")} ignored)" : string.Empty);
            await ReplanAsync().ConfigureAwait(true);
        }
        catch (ModelChangedException ex)
        {
            Forget(ex.Message);
        }
#pragma warning disable CA1031 // Show every failure in the window; an exception escaping an async command would reach Revit.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"{ToolTitle}: selection failed", ex);
            Status = StatusMessage.Error(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanRun() => !IsBusy && Slabs.CheckedCount > 0;

    /// <summary>Shows what Convert would do, without changing the model.</summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private void ReportOnly()
    {
        var todo = Runnable();
        if (todo.Count == 0)
        {
            return;
        }

        var report = new RunReport(ToolTitle) { Headline = $"Dry run: {Plural.Of(todo.Count, "slab")} would be converted. Nothing was changed.", Outcome = RunOutcome.NothingToDo };
        foreach (var plan in todo)
        {
            report.Detail(string.Create(CultureInfo.InvariantCulture,
                $"{plan.Id}  '{plan.SourceTypeName}' → '{plan.TargetTypeName}'  |  planned: {Join(plan.Infos)}  |  losses: {Join(plan.Warnings)}"));
        }

        _dialogs.ShowReport(report);
    }

    /// <summary>Converts the ticked, unblocked slabs after confirming any losses.</summary>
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

        // Last gate before anything irreversible. Recreating a slab gives it a new element id,
        // so tags, dimensions and hosted instances bound to the old one die with it. Name that
        // cost explicitly rather than burying it in the list.
        var lossy = todo.Where(p => p.Warnings.Count > 0).ToList();
        if (lossy.Count > 0)
        {
            var summary = string.Join("\n", lossy.Take(12).Select(p => string.Create(CultureInfo.InvariantCulture, $"  {p.Id}: {string.Join("; ", p.Warnings)}")));
            var more = lossy.Count > 12 ? $"\n  ... and {lossy.Count - 12} more" : string.Empty;
            if (!_dialogs.ConfirmWarning(ToolTitle,
                    $"{lossy.Count} of {Plural.Of(todo.Count, "slab")} will lose dependents that cannot be recreated:\n\n{summary}{more}\n\nProceed?"))
            {
                return;
            }
        }

        IsBusy = true;
        Status = StatusMessage.Info($"Converting {Plural.Of(todo.Count, "slab")}...");
        try
        {
            var outcome = await _service.ConvertAsync(selection.Document, todo.Select(p => p.Id).ToList(), Settings()).ConfigureAwait(true);
            _dialogs.ShowReport(outcome.Report);
            _selection = null;
            _plans = [];
            Slabs.Reset([]);
            SelectionText = "Nothing selected yet.";
            Status = outcome.Converted == outcome.Attempted
                ? StatusMessage.Success($"Converted {Plural.Of(outcome.Converted, "slab")}.")
                : StatusMessage.Error($"Converted {outcome.Converted} of {Plural.Of(outcome.Attempted, "slab")}; see the report.");
        }
        catch (ModelChangedException ex)
        {
            Forget(ex.Message);
        }
#pragma warning disable CA1031
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"{ToolTitle} failed", ex);
            Status = StatusMessage.Error($"Run aborted and rolled back: {ex.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    partial void OnTypeNameModeIndexChanged(int value) => OnOptionChanged();

    partial void OnGroupsEnabledChanged(bool value) => OnOptionChanged();

    partial void OnAllowSplittingGroupsChanged(bool value) => OnOptionChanged();

    partial void OnCreateMissingTypesChanged(bool value) => OnOptionChanged();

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

        IsBusy = true;
        try
        {
            await ReplanAsync().ConfigureAwait(true);
        }
        catch (ModelChangedException ex)
        {
            Forget(ex.Message);
        }
#pragma warning disable CA1031 // async void: nothing may escape.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"{ToolTitle}: re-planning failed", ex);
            Status = StatusMessage.Error(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private SlabConvertSettings Settings()
    {
        _settings.TypeNameMode = TypeNameModeIndex == 1 ? TypeNameMode.Convention : TypeNameMode.Same;
        _settings.GroupsEnabled = GroupsEnabled;
        _settings.AllowSplittingGroups = AllowSplittingGroups;
        _settings.CreateMissingTypes = CreateMissingTypes;
        _settings.SelectResultsAfterRun = SelectResultsAfterRun;
        return _settings;
    }

    private async Task ReplanAsync()
    {
        var selection = _selection!;
        Status = StatusMessage.Info("Analysing slabs...");
        _plans = await _service.PlanAsync(selection.Document, selection.SlabIds, Settings()).ConfigureAwait(true);
        Slabs.Reset(_plans.Select(p => new SelectableItem<long>(p.Id, p.Label, p.Detail, isChecked: !p.IsBlocked)), keepOrder: true);
        var blocked = _plans.Count(p => p.IsBlocked);
        var lossy = _plans.Count(p => !p.IsBlocked && p.Warnings.Count > 0);
        Status = StatusMessage.Info($"{Plural.Of(_plans.Count - blocked, "slab")} ready"
            + (lossy > 0 ? $", {lossy} with losses [!]" : string.Empty)
            + (blocked > 0 ? $", {blocked} blocked" : string.Empty)
            + ". Untick anything you do not want.");
        NotifyRunCommands();
    }

    /// <summary>The ticked plans that can run; ticked blocked ones are dropped with a message, as before.</summary>
    private List<SlabConversionPlan> Runnable()
    {
        var ticked = Slabs.CheckedValues.ToHashSet();
        var picked = _plans.Where(p => ticked.Contains(p.Id)).ToList();
        var blocked = picked.Where(p => p.IsBlocked).ToList();
        if (blocked.Count > 0)
        {
            _dialogs.Alert(ToolTitle,
                $"{Plural.Of(blocked.Count, "blocked slab")} dropped from the run:\n\n{string.Join("\n", blocked.Take(10).Select(p => $"{p.Label}  |  {p.Detail}"))}");
        }

        var todo = picked.Where(p => !p.IsBlocked).ToList();
        if (todo.Count == 0)
        {
            Status = StatusMessage.Error("Nothing to convert: tick at least one slab that is not blocked.");
        }

        return todo;
    }

    private void Forget(string message)
    {
        _selection = null;
        _plans = [];
        Slabs.Reset([]);
        SelectionText = "Nothing selected yet.";
        Status = StatusMessage.Error(message.Replace("The list has been refreshed; check it", "Select the slabs again", StringComparison.Ordinal));
    }

    private void NotifyRunCommands()
    {
        ReportOnlyCommand.NotifyCanExecuteChanged();
        ConvertCommand.NotifyCanExecuteChanged();
    }

    private static string Join(IReadOnlyList<string> items) => items.Count == 0 ? "-" : string.Join("; ", items);
}
