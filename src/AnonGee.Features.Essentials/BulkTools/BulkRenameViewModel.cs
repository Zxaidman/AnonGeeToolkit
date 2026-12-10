using System.Collections.ObjectModel;
using System.ComponentModel;
using AnonGee.Core.Bulk;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Text;
using AnonGee.Revit.Documents;
using AnonGee.UI.Bulk;
using AnonGee.UI.Lists;
using AnonGee.UI.Status;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnonGee.Features.Essentials.BulkTools;

/// <summary>One row of the live before-and-after preview.</summary>
/// <param name="OldName">The name today.</param>
/// <param name="NewName">The name after the rename.</param>
/// <param name="IsConflict">True when the new name is empty or taken, so the row is skipped.</param>
public sealed record RenamePreviewRow(string OldName, string NewName, bool IsConflict)
{
    /// <summary>"Rename" or "Duplicate".</summary>
    public string State => IsConflict ? "Duplicate" : "Rename";
}

/// <summary>
/// Bulk Rename: pick a kind, tick names, stack rules (find and replace, prefix, suffix, case,
/// running number), check the live preview, rename in one transaction.
/// </summary>
/// <remarks>
/// Successor of the three per-kind windows (<c>lib/anongee_bulktools/bulk_rename.py</c> 1.0.0).
/// The preview and the rename share <see cref="RenamePlan"/>, so what the preview shows is
/// exactly what runs; duplicates are reported up front instead of failing one by one.
/// </remarks>
public sealed partial class BulkRenameViewModel : ObservableObject
{
    private static readonly HashSet<string> RuleProperties =
    [
        nameof(FindText), nameof(ReplaceText), nameof(MatchCase), nameof(Prefix), nameof(Suffix), nameof(Case),
        nameof(Renumber), nameof(Start), nameof(Step), nameof(Digits), nameof(Separator), nameof(NumberAt),
    ];

    private readonly IBulkTargetRepository _repository;
    private DocumentKey? _document;
    private IReadOnlyList<NamedItem> _items = [];
    private RenamePlan? _plan;

    /// <summary>Creates the view model. Call <see cref="LoadCommand"/> to fill it.</summary>
    public BulkRenameViewModel(IBulkTargetRepository repository, BulkKindPicker picker)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        Picker = picker ?? throw new ArgumentNullException(nameof(picker));
        Picker.PropertyChanged += OnPickerChanged;
        List.CheckedChanged += (_, _) => UpdatePreview();
    }

    /// <summary>The element-type drop-down.</summary>
    public BulkKindPicker Picker { get; }

    /// <summary>What the tool works on now.</summary>
    public BulkKindInfo Info => Picker.Info;

    /// <summary>Window title.</summary>
    public string Title { get; } = "Bulk Rename";

    /// <summary>Every name of the kind; the ticked ones are renamed.</summary>
    public CheckList<long> List { get; } = new();

    /// <summary>Changed and conflicting names, before and after.</summary>
    public ObservableCollection<RenamePreviewRow> Preview { get; } = [];

    /// <summary>Text to find.</summary>
    [ObservableProperty]
    private string _findText = string.Empty;

    /// <summary>Replacement text; empty removes the found text.</summary>
    [ObservableProperty]
    private string _replaceText = string.Empty;

    /// <summary>Case-sensitive find when true.</summary>
    [ObservableProperty]
    private bool _matchCase;

    /// <summary>Text put in front of each name.</summary>
    [ObservableProperty]
    private string _prefix = string.Empty;

    /// <summary>Text put after each name.</summary>
    [ObservableProperty]
    private string _suffix = string.Empty;

    /// <summary>Letter case change.</summary>
    [ObservableProperty]
    private NameCase _case = NameCase.Keep;

    /// <summary>Adds a running number when true.</summary>
    [ObservableProperty]
    private bool _renumber;

    /// <summary>First number.</summary>
    [ObservableProperty]
    private int _start = 1;

    /// <summary>Added per name.</summary>
    [ObservableProperty]
    private int _step = 1;

    /// <summary>Minimum digits.</summary>
    [ObservableProperty]
    private int _digits = 2;

    /// <summary>Text between the name and the number.</summary>
    [ObservableProperty]
    private string _separator = " ";

    /// <summary>Where the number goes.</summary>
    [ObservableProperty]
    private NumberPosition _numberAt = NumberPosition.After;

    /// <summary>"12 to rename · 2 duplicates".</summary>
    [ObservableProperty]
    private string _previewText = string.Empty;

    /// <summary>Footer badge.</summary>
    [ObservableProperty]
    private StatusMessage _status = StatusMessage.Info("Loading...");

    /// <summary>True while a call into Revit is running.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RenameCommand))]
    private bool _isBusy;

    /// <summary>The rules as the inputs stand.</summary>
    public RenameRules Rules => new()
    {
        Find = FindText,
        Replace = ReplaceText,
        MatchCase = MatchCase,
        Prefix = Prefix,
        Suffix = Suffix,
        Case = Case,
        Renumber = Renumber,
        Start = Start,
        Step = Step,
        Digits = Digits,
        Separator = Separator,
        NumberAt = NumberAt,
    };

    /// <summary>Reads the names of the selected kind from the active model.</summary>
    [RelayCommand]
    private async Task LoadAsync()
    {
        IsBusy = true;
        try
        {
            await ReloadAsync().ConfigureAwait(true);
            Status = StatusMessage.Info($"{Plural.Of(_items.Count, Info.Noun, Info.Plural)} in model");
        }
#pragma warning disable CA1031 // Show every failure in the window; an exception escaping an async command would reach Revit.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"{Title}: loading failed", ex);
            Status = StatusMessage.Error(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanRename() => !IsBusy && _plan is { Steps.Count: > 0 };

    /// <summary>Renames what the preview shows, in one transaction.</summary>
    [RelayCommand(CanExecute = nameof(CanRename))]
    private async Task RenameAsync()
    {
        if (_document is null || _plan is null || _plan.Steps.Count == 0)
        {
            return;
        }

        var plan = _plan;
        var target = Info.Key;
        IsBusy = true;
        Status = StatusMessage.Info($"Renaming {Plural.Of(plan.Steps.Count, Info.Noun, Info.Plural)}...");
        try
        {
            var summary = await _repository.RenameAsync(target, _document, plan.Steps).ConfigureAwait(true);
            summary = summary with { Skipped = summary.Skipped + plan.Collisions.Count };
            Picker.RecordUse(target);
            await ReloadAsync().ConfigureAwait(true);
            Status = StatusMessage.Success(summary.Describe("Renamed", Info.Noun, "empty, duplicate or locked"));
        }
        catch (ModelChangedException ex)
        {
            Status = StatusMessage.Error(ex.Message);
            await TryReloadAsync().ConfigureAwait(true);
        }
#pragma warning disable CA1031 // Show every failure in the window; an exception escaping an async command would reach Revit.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"{Title} failed", ex);
            Status = StatusMessage.Error(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is not null && RuleProperties.Contains(e.PropertyName))
        {
            UpdatePreview();
        }
    }

    private async void OnPickerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(BulkKindPicker.Selected))
        {
            return;
        }

        OnPropertyChanged(nameof(Info));
        await LoadAsync().ConfigureAwait(true); // LoadAsync catches everything; async void is safe here.
    }

    /// <summary>Reloads after a model switch; a failure here only leaves the old list.</summary>
    private async Task TryReloadAsync()
    {
        try
        {
            await ReloadAsync().ConfigureAwait(true);
        }
#pragma warning disable CA1031
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"{Title}: reload failed", ex);
        }
    }

    private async Task ReloadAsync()
    {
        var snapshot = await _repository.LoadAsync(Info.Key).ConfigureAwait(true);
        _document = snapshot.Document;
        _items = snapshot.Items;

        // Every name starts ticked: find and replace narrows itself, and the preview shows
        // exactly what a prefix or number would touch before anything runs.
        List.SearchText = string.Empty;
        List.Reset(_items.Select(i => new SelectableItem<long>(i.Id, i.Name, i.Detail, isChecked: true)), keepOrder: true);
    }

    private void UpdatePreview()
    {
        var ticked = List.CheckedValues.ToHashSet();
        var selected = _items.Where(i => ticked.Contains(i.Id)).ToList();
        var rules = Rules;
        _plan = rules.IsEmpty ? null : RenamePlan.Create(_items, selected, rules, Info.Scope);

        Preview.Clear();
        if (_plan is not null)
        {
            foreach (var step in _plan.Steps)
            {
                Preview.Add(new RenamePreviewRow(step.OldName, step.NewName, false));
            }

            foreach (var step in _plan.Collisions)
            {
                Preview.Add(new RenamePreviewRow(step.OldName, step.NewName, true));
            }
        }

        PreviewText = _plan is null
            ? $"Set a rule to preview · {Plural.Of(selected.Count, Info.Noun, Info.Plural)} ticked"
            : _plan.Collisions.Count == 0
                ? $"{Plural.Of(_plan.Steps.Count, Info.Noun, Info.Plural)} to rename"
                : $"{Plural.Of(_plan.Steps.Count, Info.Noun, Info.Plural)} to rename · {Plural.Of(_plan.Collisions.Count, "duplicate")} skipped";
        RenameCommand.NotifyCanExecuteChanged();
    }
}
