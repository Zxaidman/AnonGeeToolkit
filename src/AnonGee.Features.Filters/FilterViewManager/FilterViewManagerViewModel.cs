using System.Collections.ObjectModel;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Filters;
using AnonGee.Core.Text;
using AnonGee.Revit.Documents;
using AnonGee.UI.Dialogs;
using AnonGee.UI.Status;
using AnonGee.UI.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnonGee.Features.Filters.FilterViewManager;

/// <summary>
/// Filter View Manager: build a rule down Category &gt; Family &gt; Type &gt; Parameter, save it
/// to a store, and press it to isolate its matches in the active view. Nothing but
/// "Make filter" writes to the project.
/// </summary>
public sealed partial class FilterViewManagerViewModel : ObservableObject
{
    /// <summary>The family choice that means any.</summary>
    public const string AnyFamily = "(any family)";

    /// <summary>The type choice that means any.</summary>
    public const string AnyType = "(any type)";

    private const string JsonFilter = "Filter View rules (*.json)|*.json|All files (*.*)|*.*";

    private readonly IFilterViewRepository _repository;
    private readonly FilterRuleStore _store;
    private readonly IDialogService _dialogs;
    private readonly FilterViewLog _log;
    private readonly HashSet<string> _picked = new(StringComparer.Ordinal);
    private IReadOnlyList<string> _categories = [];
    private IReadOnlyList<OfferedParameter> _parameters = [];
    private FilterRuleSet _ruleSet = new();
    private List<string> _keepSelected = [];
    private DocumentKey? _document;
    private string? _editingId;
    private string? _projectPath;
    private string? _sharedPath;
    private string _filterPrefix = ViewFilterPlan.DefaultPrefix;
    private string? _pendingFamily;
    private string? _pendingType;
    private bool _rebuilding;
    private bool _counting;
    private bool _countWanted;

    /// <summary>Creates the view model. Call <see cref="ReadModelCommand"/> once the window shows.</summary>
    public FilterViewManagerViewModel(IFilterViewRepository repository, FilterRuleStore store, IDialogService dialogs, FilterViewLog log, IFilterViewPrompts prompts)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        Prompts = prompts ?? throw new ArgumentNullException(nameof(prompts));
        Families.Add(AnyFamily);
        Types.Add(AnyType);
    }

    /// <summary>The window's own dialogs.</summary>
    public IFilterViewPrompts Prompts { get; }

    /// <summary>The window title.</summary>
    public string Title { get; } = "Filter View Manager";

    /// <summary>The categories shown (search and "hide un-ticked" applied).</summary>
    public ObservableCollection<CategoryItem> CategoryRows { get; } = [];

    /// <summary>"(any family)" and the ticked categories' families.</summary>
    public ObservableCollection<string> Families { get; } = [];

    /// <summary>"(any type)" and the types (of the family, when one is chosen).</summary>
    public ObservableCollection<string> Types { get; } = [];

    /// <summary>Parameters for the condition rows, the unfilterable ones marked.</summary>
    public ObservableCollection<string> ParameterChoices { get; } = [];

    /// <summary>The rule's conditions.</summary>
    public ObservableCollection<ConditionEditorRow> Conditions { get; } = [];

    /// <summary>The saved rules.</summary>
    public ObservableCollection<RuleListItem> Rules { get; } = [];

    /// <summary>Narrows the category list.</summary>
    [ObservableProperty]
    private string _categorySearch = string.Empty;

    /// <summary>Shows only ticked categories.</summary>
    [ObservableProperty]
    private bool _hideUnpicked;

    /// <summary>The family narrowing.</summary>
    [ObservableProperty]
    private string _family = AnyFamily;

    /// <summary>The type narrowing.</summary>
    [ObservableProperty]
    private string _typeName = AnyType;

    /// <summary>AND (true) or OR.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MatchAny))]
    private bool _matchAll = true;

    /// <summary>The rule's name.</summary>
    [ObservableProperty]
    private string _ruleName = string.Empty;

    /// <summary>Saved on this workstation.</summary>
    [ObservableProperty]
    private bool _storeMachine = true;

    /// <summary>Saved beside the model.</summary>
    [ObservableProperty]
    private bool _storeProject;

    /// <summary>Saved in the shared file.</summary>
    [ObservableProperty]
    private bool _storeShared;

    /// <summary>The model has been saved, so it has a folder for a project store.</summary>
    [ObservableProperty]
    private bool _isProjectAvailable;

    /// <summary>A shared file has been chosen.</summary>
    [ObservableProperty]
    private bool _isSharedAvailable;

    /// <summary>Where a save will land, and why it cannot land elsewhere.</summary>
    [ObservableProperty]
    private string _storeHint = "Rules here follow you into the next project.";

    /// <summary>How many rows the rule list has.</summary>
    [ObservableProperty]
    private int _ruleCount;

    /// <summary>The rule's first problem, or the rule read back as a sentence.</summary>
    [ObservableProperty]
    private string _problemText = string.Empty;

    /// <summary>The live count beside the buttons ("counting..." while it catches up).</summary>
    [ObservableProperty]
    private string _liveCount = string.Empty;

    /// <summary>The status line.</summary>
    [ObservableProperty]
    private StatusMessage _status = StatusMessage.Info("Pressing a rule isolates its matches in the active view only. Nothing is written to the project.");

    /// <summary>A call to Revit is running.</summary>
    [ObservableProperty]
    private bool _isBusy;

    /// <summary>Radio binding for OR.</summary>
    public bool MatchAny
    {
        get => !MatchAll;
        set => MatchAll = !value;
    }

    /// <summary>Reads the model: categories, active view, where its project store is.</summary>
    [RelayCommand]
    private Task ReadModelAsync() => Run("reading the model", async () =>
    {
        Status = StatusMessage.Info("Re-reading the model...");
        var info = await _repository.ReadModelAsync().ConfigureAwait(true);
        _document = info.Document;
        _categories = info.Categories;
        _projectPath = info.ProjectPath;
        _sharedPath = _store.SharedPath();
        _filterPrefix = _store.FilterPrefix() ?? ViewFilterPlan.DefaultPrefix;
        _log.Record("UI", $"Revit {info.Revit}; document {info.Document.Title}; workshared {info.Workshared}; view {info.View}; "
            + $"{info.Categories.Count} categories; machine store {_store.MachinePath}; project store {_projectPath ?? "none"}");
        RebuildCategories();
        LoadSavedRules();
        ShowStore(Destination());
        var note = info.CanIsolate ? info.View : $"{info.View} — {info.Why}";
        var message = $"{info.Categories.Count} categories. Active view: {note}";
        Status = info.CanIsolate ? StatusMessage.Info(message) : StatusMessage.Error(message);
        await RefreshCascadeAsync().ConfigureAwait(true);
    });

    /// <summary>Ticks every category shown.</summary>
    [RelayCommand]
    private Task CheckAllAsync() => SetShownAsync(true);

    /// <summary>Unticks every category shown.</summary>
    [RelayCommand]
    private Task CheckNoneAsync() => SetShownAsync(false);

    /// <summary>Adds an empty condition row.</summary>
    [RelayCommand]
    private void AddCondition()
    {
        var row = new ConditionEditorRow(null, OnConditionChanged);
        row.Offer(ParameterChoices);
        Conditions.Add(row);
        Validate();
    }

    /// <summary>Removes a condition row.</summary>
    [RelayCommand]
    private void RemoveCondition(ConditionEditorRow? row)
    {
        if (row is not null && Conditions.Remove(row))
        {
            Validate();
        }
    }

    /// <summary>Clears the editor for a new rule.</summary>
    [RelayCommand]
    private Task NewRuleAsync() => Run("starting a new rule", async () =>
    {
        _editingId = null;
        _rebuilding = true;
        try
        {
            RuleName = string.Empty;
            _picked.Clear();
            Conditions.Clear();
            MatchAll = true;
            foreach (var row in Rules)
            {
                row.IsSelected = false;
            }
        }
        finally
        {
            _rebuilding = false;
        }

        ShowStore(RuleSource.Machine);
        RebuildCategories();
        await RefreshCascadeAsync().ConfigureAwait(true);
        Status = StatusMessage.Info("New rule. Tick the categories it should look in.");
    });

    /// <summary>Saves the rule in the editor to its store.</summary>
    [RelayCommand]
    private void SaveRule()
    {
        var problems = Validate();
        if (problems.Count > 0)
        {
            Status = StatusMessage.Error(problems[0]);
            return;
        }

        var rule = CurrentRule();
        var existing = _ruleSet.Find(rule.Id);
        if (existing is null)
        {
            _ruleSet.Add(rule);
        }
        else
        {
            var order = existing.Order;
            _ruleSet.Remove(existing.Id);
            _ruleSet.Add(rule);
            _ruleSet.Move(rule.Id, order);
        }

        _editingId = rule.Id;
        _keepSelected = [rule.Id];
        Write();
    }

    /// <summary>Copies the selected rules under new names.</summary>
    [RelayCommand]
    private void Duplicate()
    {
        var chosen = SelectedRules();
        if (chosen.Count == 0)
        {
            Status = StatusMessage.Error("Select a rule to duplicate.");
            return;
        }

        foreach (var rule in chosen)
        {
            if (_ruleSet.Duplicate(rule.Id) is { } copy)
            {
                copy.Source = FilterRuleStore.Destination(rule.Source, IsProjectAvailable, IsSharedAvailable);
            }
        }

        Write();
    }

    /// <summary>Deletes the selected rules, after asking.</summary>
    [RelayCommand]
    private void DeleteRules()
    {
        var chosen = SelectedRules();
        if (chosen.Count == 0)
        {
            Status = StatusMessage.Error("Select a rule to delete.");
            return;
        }

        var named = string.Join(", ", chosen.Take(6).Select(r => r.Name)) + (chosen.Count > 6 ? $", and {chosen.Count - 6} more" : string.Empty);
        var stores = string.Join(", ", chosen.Select(r => r.Source.Length > 0 ? r.Source : RuleSource.Machine).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
        var what = chosen.Count == 1 ? $"'{chosen[0].Name}'" : $"{chosen.Count} rules";
        if (!_dialogs.Confirm("Delete rules", $"Delete {what}? Nothing in the model changes.\n\n{named}\n\nFrom: {stores}", "Delete", MessageKind.Warning))
        {
            return;
        }

        var gone = chosen.Select(r => r.Id).ToList();
        _ruleSet.RemoveMany(gone);
        if (_editingId is not null && gone.Contains(_editingId))
        {
            _editingId = null;
        }

        Write();
    }

    /// <summary>Moves the selected rules up one place.</summary>
    [RelayCommand]
    private void MoveUp() => Move(MoveDestination.Up);

    /// <summary>Moves the selected rules down one place.</summary>
    [RelayCommand]
    private void MoveDown() => Move(MoveDestination.Down);

    /// <summary>Sends the selected rules to the top.</summary>
    [RelayCommand]
    private void MoveTop() => Move(MoveDestination.Top);

    /// <summary>Sends the selected rules to the bottom.</summary>
    [RelayCommand]
    private void MoveBottom() => Move(MoveDestination.Bottom);

    /// <summary>Writes the selected rules (or all) to a file.</summary>
    [RelayCommand]
    private void Export()
    {
        var chosen = SelectedRules();
        var going = chosen.Count > 0 ? chosen : _ruleSet.ToList();
        if (going.Count == 0)
        {
            Status = StatusMessage.Error("There are no rules to export.");
            return;
        }

        var path = _dialogs.SaveFile("Export filter view rules", JsonFilter, FilterRuleStore.FileName);
        if (path is null)
        {
            return;
        }

        if (_store.Export(going, path) is { } error)
        {
            Status = StatusMessage.Error($"Could not write {path}: {error}");
            return;
        }

        _log.Record("FEAT-12", $"exported {going.Count} rule(s) to {path}");
        Status = StatusMessage.Success($"Exported {Plural.Of(going.Count, chosen.Count > 0 ? "selected rule" : "rule")} to {path}");
    }

    /// <summary>Adds the rules from a file; nothing is replaced.</summary>
    [RelayCommand]
    private void Import()
    {
        var path = _dialogs.OpenFile("Import filter view rules", JsonFilter);
        if (path is null)
        {
            return;
        }

        var (coming, problem) = FilterRuleStore.Import(path);
        if (coming is null)
        {
            _log.Record("FEAT-12", $"import refused: {problem}");
            Status = StatusMessage.Error(problem);
            return;
        }

        var destination = Destination();
        var (added, renamed) = _ruleSet.Merge(coming, destination);
        _log.Record("FEAT-12", $"imported {added} rule(s) from {path}, {renamed} renamed");
        if (!Write())
        {
            return;
        }

        var where = destination switch
        {
            RuleSource.Project => "this project",
            RuleSource.Shared => "the shared file",
            _ => "this workstation",
        };
        var renames = renamed > 0 ? $", {renamed} renamed because the name was taken" : string.Empty;
        Status = StatusMessage.Success($"Imported {Plural.Of(added, "rule")}{renames}. They were saved to {where}.");
    }

    /// <summary>Points this workstation at the office's shared rules file.</summary>
    [RelayCommand]
    private void ChooseShared()
    {
        var path = Prompts.ChooseSharedFile(_sharedPath);
        if (path is null)
        {
            return;
        }

        if (_store.SetSharedPath(path) is { } error)
        {
            Status = StatusMessage.Error($"Could not remember that choice: {error}");
            return;
        }

        _sharedPath = _store.SharedPath();
        _log.Record("FEAT-19", $"shared store set to {_sharedPath}");
        LoadSavedRules();
        ShowStore(Destination());
        Status = StatusMessage.Success($"Shared rules: {_sharedPath}");
    }

    /// <summary>Counts the matches in the active view, and in the whole model.</summary>
    [RelayCommand]
    private Task CountAsync() => WithRule("counting", async (document, rule) =>
    {
        Status = StatusMessage.Info("Counting...");
        var outcome = await _repository.CountAsync(document, rule, deep: true).ConfigureAwait(true);
        LiveCount = MatchGap.CountLabel(outcome.Count, outcome.InModel, "matched");
        var hidden = Hidden(outcome, "UI");
        Status = hidden.Length > 0 ? StatusMessage.Error(hidden) : StatusMessage.Info("Counted in the active view. Nothing changed.");
    });

    /// <summary>Isolates the matches in the active view.</summary>
    [RelayCommand]
    private Task ApplyAsync() => WithRule("isolating", async (document, rule) =>
    {
        Status = StatusMessage.Info("Isolating...");
        var outcome = await _repository.IsolateAsync(document, rule).ConfigureAwait(true);
        if (outcome.Message.Length > 0)
        {
            Status = StatusMessage.Error(outcome.Message);
            return;
        }

        LiveCount = MatchGap.CountLabel(outcome.Count, outcome.InModel, "isolated");
        var hidden = Hidden(outcome, "UI");
        Status = hidden.Length > 0
            ? StatusMessage.Error(hidden)
            : StatusMessage.Success($"Isolated in the active view{(outcome.Replaced ? ", replacing what was shown" : string.Empty)}. Nothing was written to the project.");
    });

    /// <summary>Puts the matches into Revit's selection.</summary>
    [RelayCommand]
    private Task SelectAsync() => WithRule("selecting", async (document, rule) =>
    {
        var outcome = await _repository.SelectAsync(document, rule).ConfigureAwait(true);
        LiveCount = MatchGap.CountLabel(outcome.Count, outcome.InModel, "selected");
        var hidden = Hidden(outcome, "UI");
        Status = hidden.Length > 0 ? StatusMessage.Error(hidden) : StatusMessage.Success("Pushed to Revit's selection.");
    });

    /// <summary>Puts the active view back.</summary>
    [RelayCommand]
    private Task ClearAsync() => Run("clearing the view", async () =>
    {
        var (ok, message) = await _repository.ClearAsync(RequireDocument()).ConfigureAwait(true);
        LiveCount = string.Empty;
        Status = ok
            ? StatusMessage.Success(message.Length > 0 ? message : "The view is back to normal.")
            : StatusMessage.Error(message);
    });

    /// <summary>Creates a real Revit view filter from the rule, after showing exactly what.</summary>
    [RelayCommand]
    private Task MakeFilterAsync() => WithRule("creating a view filter", async (document, rule) =>
    {
        var reasons = ViewFilterPlan.Refusals(rule, _parameters.Where(p => p.Filterable).Select(p => p.Name));
        if (reasons.Count > 0)
        {
            _log.Record("FEAT-13", $"refused: {string.Join("; ", reasons)}");
            _dialogs.Alert("Not a Revit view filter",
                "This rule still works here -- pressing it isolates, which does not need a filter. Revit's own filters are narrower, in these ways:\n\n- "
                + string.Join("\n- ", reasons));
            Status = StatusMessage.Error(reasons[0]);
            return;
        }

        var chosen = Prompts.ConfirmFilterName(
            "This WRITES to the model. The filter appears in Manage > Filters, survives a save, prints, and everyone who opens the model will see it. "
            + "It is not added to any view -- add it in Visibility/Graphics, as you would one made by hand. Undo removes it.",
            ViewFilterPlan.FilterName(rule, _filterPrefix),
            string.Join("\n", ViewFilterPlan.Plan(rule, _filterPrefix)));
        if (chosen is null)
        {
            _log.Record("FEAT-13", "cancelled at the confirmation");
            Status = StatusMessage.Info("Nothing was created.");
            return;
        }

        chosen = chosen.Trim();
        if (chosen.Length == 0)
        {
            Status = StatusMessage.Error("A filter needs a name.");
            return;
        }

        // A typed name that keeps the rule name and changes what is before it changes the
        // convention, so the next filter is offered with the same prefix.
        if (ViewFilterPlan.PrefixOf(chosen, rule) is { } implied && implied != _filterPrefix)
        {
            _filterPrefix = implied;
            if (_store.SetFilterPrefix(implied) is { } error)
            {
                FileLog.Info($"Filter View Manager: prefix not remembered: {error}");
            }

            _log.Record("FEAT-13", $"filter prefix is now '{implied}'");
        }

        Status = StatusMessage.Info($"Creating {chosen}...");
        var (id, why) = await _repository.MakeFilterAsync(document, rule, chosen).ConfigureAwait(true);
        if (id == 0)
        {
            var reason = why.Length > 0 ? why : "Nothing was created.";
            _log.Record("FEAT-13", $"not created: {reason}");
            _dialogs.Alert("No filter was created", reason, MessageKind.Warning);
            Status = StatusMessage.Error(reason);
            return;
        }

        _log.Record("FEAT-13", $"created {chosen} (id {id})");
        Status = StatusMessage.Success($"Created '{chosen}' in Manage > Filters. It is not on any view yet -- add it in Visibility/Graphics. Undo removes it.");
    });

    /// <summary>Isolates the rule in several views at once.</summary>
    [RelayCommand]
    private Task ViewsAsync() => WithRule("isolating in several views", async (document, rule) =>
    {
        Status = StatusMessage.Info("Reading the views...");
        var views = await _repository.ViewsAsync(document).ConfigureAwait(true);
        var chosen = Prompts.PickViews(views, $"Isolating '{(RuleName.Length > 0 ? RuleName : "this rule")}'");
        if (chosen is null || chosen.Count == 0)
        {
            Status = StatusMessage.Info("No views ticked, so nothing was changed.");
            return;
        }

        Status = StatusMessage.Info($"Isolating in {Plural.Of(chosen.Count, "view")}...");
        var (done, reports) = await _repository.IsolateManyAsync(document, rule, chosen).ConfigureAwait(true);
        ReportMany(done, reports);
    });

    /// <summary>Shows the dockable pane.</summary>
    [RelayCommand]
    private Task PanelAsync() => Run("showing the panel", async () =>
    {
        if (!FilterViewPane.IsRegistered)
        {
            Status = StatusMessage.Error($"The panel could not be registered at Revit start: {FilterViewPane.RegistrationProblem}");
            return;
        }

        await _repository.ShowPaneAsync().ConfigureAwait(true);
        Status = StatusMessage.Success("The panel is docked under the ribbon. Drag it to either edge if you would rather have it there.");
    });

    /// <summary>Shows what the tool has done this session, and opens the log folder.</summary>
    [RelayCommand]
    private void Diagnostics()
    {
        var lines = _log.Lines();
        var body = lines.Count == 0 ? "Nothing recorded yet this session." : string.Join("\n", lines.TakeLast(25));
        _dialogs.Alert("Filter View Manager diagnostics", $"{body}\n\nThe full log is in:\n{FileLog.Directory}");
        Prompts.OpenFolder(FileLog.Directory);
    }

    partial void OnCategorySearchChanged(string value) => RebuildCategories();

    partial void OnHideUnpickedChanged(bool value) => RebuildCategories();

    partial void OnFamilyChanged(string value)
    {
        if (!_rebuilding)
        {
            _ = Run("reading types", ReadTypesAsync);
        }
    }

    partial void OnTypeNameChanged(string value) => Validate();

    partial void OnMatchAllChanged(bool value) => Validate();

    partial void OnRuleNameChanged(string value) => Validate();

    partial void OnStoreMachineChanged(bool value) => OnStoreChanged(value);

    partial void OnStoreProjectChanged(bool value) => OnStoreChanged(value);

    partial void OnStoreSharedChanged(bool value) => OnStoreChanged(value);

    /// <summary>Called when the rule list selection changes.</summary>
    private void OnRuleSelectionChanged()
    {
        if (_rebuilding)
        {
            return;
        }

        var selected = Rules.Where(r => r.IsSelected).ToList();
        if (selected.Count != 1)
        {
            if (selected.Count > 1)
            {
                Status = StatusMessage.Info($"{selected.Count} rules selected. Duplicate, Delete and the Move buttons act on all of them.");
            }

            return;
        }

        // The editor holds one rule, so it loads only when exactly one is selected: picking
        // several never discards what was being edited.
        if (_ruleSet.Find(selected[0].RuleId) is { } rule)
        {
            _ = Run("loading the rule", () => LoadRuleAsync(rule));
        }
    }

    private async Task LoadRuleAsync(FilterRule rule)
    {
        _editingId = rule.Id;
        _rebuilding = true;
        try
        {
            RuleName = rule.Name;
            _picked.Clear();
            _picked.UnionWith(rule.Categories);
            MatchAll = rule.Match == MatchMode.All;
            Conditions.Clear();
            foreach (var condition in rule.Conditions)
            {
                Conditions.Add(new ConditionEditorRow(condition, OnConditionChanged));
            }
        }
        finally
        {
            _rebuilding = false;
        }

        ShowStore(rule.Source);
        _pendingFamily = rule.Family;
        _pendingType = rule.TypeName;
        RebuildCategories();
        await RefreshCascadeAsync().ConfigureAwait(true);
        Status = StatusMessage.Info($"Loaded '{rule.Name}'. Press Apply to isolate what it matches.");
    }

    private void OnCategoryToggled(CategoryItem item)
    {
        if (_rebuilding)
        {
            return;
        }

        if (item.IsPicked)
        {
            _picked.Add(item.Name);
        }
        else
        {
            _picked.Remove(item.Name);
        }

        _ = Run("reading the categories", RefreshCascadeAsync);
    }

    private async Task SetShownAsync(bool value)
    {
        foreach (var row in CategoryRows)
        {
            if (value)
            {
                _picked.Add(row.Name);
            }
            else
            {
                _picked.Remove(row.Name);
            }
        }

        RebuildCategories();
        await Run("reading the categories", RefreshCascadeAsync).ConfigureAwait(true);
    }

    private void RebuildCategories()
    {
        var needle = FilterNames.Key(CategorySearch);
        _rebuilding = true;
        try
        {
            CategoryRows.Fill(_categories
                .Where(n => needle.Length == 0 || FilterNames.Key(n).Contains(needle, StringComparison.Ordinal))
                .Where(n => !HideUnpicked || _picked.Contains(n))
                .Select(n => new CategoryItem(n, _picked.Contains(n), OnCategoryToggled)));
        }
        finally
        {
            _rebuilding = false;
        }
    }

    // What the ticked categories offer: families, types, parameters. A loaded rule's family
    // and type are selected once their lists arrive.
    private async Task RefreshCascadeAsync()
    {
        if (_picked.Count == 0 || _document is null)
        {
            _pendingFamily = null;
            _pendingType = null;
            FillCombo(Families, AnyFamily, []);
            FillCombo(Types, AnyType, []);
            _parameters = [];
            FillParameters();
            Validate();
            return;
        }

        Status = StatusMessage.Info("Reading families, types and parameters...");
        var picked = _picked.Order(StringComparer.Ordinal).ToList();
        var cascade = await _repository.CascadeAsync(_document, picked, null).ConfigureAwait(true);
        FillCombo(Families, AnyFamily, cascade.Families);
        FillCombo(Types, AnyType, cascade.Types);
        _parameters = cascade.Parameters;
        FillParameters();
        if (_pendingFamily is not null)
        {
            SelectQuietly(Families, _pendingFamily, v => Family = v);
            _pendingFamily = null;
            await ReadTypesAsync().ConfigureAwait(true);
        }
        else if (_pendingType is not null)
        {
            SelectQuietly(Types, _pendingType, v => TypeName = v);
            _pendingType = null;
        }

        Validate();
        Status = _parameters.Count == 0
            ? StatusMessage.Error($"No parameters found for {string.Join(" + ", picked)}. Nothing of that category is placed, none of its types answered, "
                + "and Revit offered no filterable parameters for it either. A rule on the cascade alone still works.")
            : StatusMessage.Info($"{Plural.Of(cascade.Families.Count, "family", "families")}, {Plural.Of(cascade.Types.Count, "type")}, {Plural.Of(_parameters.Count, "parameter")} "
                + $"({_parameters.Count(p => p.Filterable)} usable in a Revit view filter)");
    }

    private async Task ReadTypesAsync()
    {
        if (_picked.Count == 0 || _document is null)
        {
            return;
        }

        var types = await _repository.TypesAsync(_document, _picked.Order(StringComparer.Ordinal).ToList(), Chosen(Family, AnyFamily)).ConfigureAwait(true);
        FillCombo(Types, AnyType, types);
        if (_pendingType is not null)
        {
            SelectQuietly(Types, _pendingType, v => TypeName = v);
            _pendingType = null;
        }

        Validate();
        Status = StatusMessage.Info($"{Plural.Of(types.Count, "type")}");
    }

    private void FillCombo(ObservableCollection<string> combo, string blank, IReadOnlyList<string> items)
    {
        _rebuilding = true;
        try
        {
            var keep = ReferenceEquals(combo, Families) ? Family : TypeName;
            combo.Fill([blank, .. items]);
            var selected = items.FirstOrDefault(i => FilterNames.Same(i, keep)) ?? blank;
            if (ReferenceEquals(combo, Families))
            {
                Family = selected;
            }
            else
            {
                TypeName = selected;
            }
        }
        finally
        {
            _rebuilding = false;
        }
    }

    private void SelectQuietly(ObservableCollection<string> combo, string wanted, Action<string> set)
    {
        _rebuilding = true;
        try
        {
            if (combo.FirstOrDefault(i => FilterNames.Same(i, wanted)) is { } found)
            {
                set(found);
            }
        }
        finally
        {
            _rebuilding = false;
        }
    }

    private void FillParameters()
    {
        _rebuilding = true;
        try
        {
            var keep = Conditions.Select(c => (Row: c, Name: c.ParameterName)).ToList();
            ParameterChoices.Fill(_parameters.Select(p => p.Filterable ? p.Name : p.Name + ConditionEditorRow.NotFilterable));
            foreach (var (row, name) in keep)
            {
                row.PendingParameter = name.Length > 0 ? name : row.PendingParameter;
                row.Offer(ParameterChoices);
            }
        }
        finally
        {
            _rebuilding = false;
        }
    }

    private void OnConditionChanged()
    {
        if (!_rebuilding)
        {
            Validate();
        }
    }

    private bool IsFilterable(string parameter) =>
        _parameters.FirstOrDefault(p => FilterNames.Same(p.Name, parameter))?.Filterable ?? true;

    private FilterRule CurrentRule() => new(
        RuleName,
        _picked.Order(StringComparer.Ordinal),
        Chosen(Family, AnyFamily),
        Chosen(TypeName, AnyType),
        MatchAll ? MatchMode.All : MatchMode.Any,
        Conditions.Select(c => c.Read(IsFilterable(c.ParameterName))),
        _editingId,
        source: Destination());

    private static string? Chosen(string? value, string blank) => string.IsNullOrEmpty(value) || value == blank ? null : value;

    // Asked through Destination rather than read off the radios, so a rule is never marked for
    // a file that does not exist (a model never saved, no shared file chosen).
    private string Destination()
    {
        var wanted = StoreProject ? RuleSource.Project : StoreShared ? RuleSource.Shared : RuleSource.Machine;
        return FilterRuleStore.Destination(wanted, IsProjectAvailable, IsSharedAvailable);
    }

    private void ShowStore(string? source)
    {
        IsProjectAvailable = !string.IsNullOrEmpty(_projectPath);
        IsSharedAvailable = !string.IsNullOrEmpty(_sharedPath);
        var landing = FilterRuleStore.Destination(source, IsProjectAvailable, IsSharedAvailable);
        _rebuilding = true;
        try
        {
            StoreProject = landing == RuleSource.Project;
            StoreShared = landing == RuleSource.Shared;
            StoreMachine = landing == RuleSource.Machine;
        }
        finally
        {
            _rebuilding = false;
        }

        ShowStoreHint();
    }

    // A greyed choice that does not say why looks broken; this sentence says why.
    private void ShowStoreHint()
    {
        StoreHint = (StoreProject && IsProjectAvailable, StoreShared && IsSharedAvailable) switch
        {
            (true, _) => $"Travels with the model: {_projectPath}",
            (_, true) => $"Everyone pointed at this file shares it: {_sharedPath}",
            _ when !IsProjectAvailable && !IsSharedAvailable =>
                "Saved on this workstation. \"This project\" needs the model saved first -- it has no folder yet. \"Shared\" needs a file chosen; press Choose.",
            _ when !IsProjectAvailable =>
                "Saved on this workstation. \"This project\" needs the model saved first: it has never been saved, so there is no folder to put a rules file in.",
            _ when !IsSharedAvailable =>
                "Saved on this workstation. \"Shared\" needs a file chosen first -- press Choose and pick the one your office uses.",
            _ => $"Follows you into the next project: {_store.MachinePath}",
        };
    }

    private void OnStoreChanged(bool isChecked)
    {
        if (_rebuilding || !isChecked)
        {
            return;
        }

        ShowStoreHint();
        Validate();
    }

    private IReadOnlyList<string> Validate()
    {
        var rule = CurrentRule();
        var problems = rule.Problems();
        ProblemText = problems.Count > 0 ? problems[0] : rule.Summary();
        BumpCount(problems);
        return problems;
    }

    // The rule changed, so the number on screen is now wrong: said at once, counted next.
    private void BumpCount(IReadOnlyList<string> problems)
    {
        if (_rebuilding)
        {
            return;
        }

        if (problems.Count > 0 || _document is null)
        {
            _countWanted = false;
            LiveCount = string.Empty;
            return;
        }

        _countWanted = true;
        LiveCount = "counting...";
        _ = PumpCountAsync();
    }

    // No timer: the count clocks itself off its own answers. A change while a count is in
    // flight only sets the flag; the answer pumps again. Requests never stack and the flags
    // cannot wedge (the Python tool's timer once never ticked and sat on "counting...").
    private async Task PumpCountAsync()
    {
        if (_counting || !_countWanted || _document is null)
        {
            return;
        }

        var rule = CurrentRule();
        if (rule.Problems().Count > 0)
        {
            _countWanted = false;
            LiveCount = string.Empty;
            return;
        }

        _countWanted = false;
        _counting = true;
        try
        {
            var outcome = await _repository.CountAsync(_document, rule, deep: false).ConfigureAwait(true);
            LiveCount = MatchGap.CountLabel(outcome.Count, outcome.InModel, "matched");
        }
#pragma warning disable CA1031 // The live count is a note: a failure is said, never thrown.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            _log.Record("FEAT-8", $"the live count failed: {ex.Message}");
            LiveCount = string.Empty;
            Status = StatusMessage.Error(ex.Message);
        }
        finally
        {
            _counting = false;
        }

        await PumpCountAsync().ConfigureAwait(true);
    }

    private void LoadSavedRules()
    {
        _ruleSet = _store.LoadAll(_projectPath, _sharedPath);
        RebuildRules();
    }

    private void RebuildRules()
    {
        var keep = _keepSelected.ToHashSet(StringComparer.Ordinal);
        _keepSelected = [];
        _rebuilding = true;
        try
        {
            Rules.Fill(_ruleSet.Grouped().Select(g => new RuleListItem(g, OnRuleSelectionChanged)));
            foreach (var row in Rules.Where(r => r.RuleIds.Any(keep.Contains)))
            {
                row.IsSelected = true;
            }
        }
        finally
        {
            _rebuilding = false;
        }

        RuleCount = Rules.Count;
    }

    private List<FilterRule> SelectedRules()
    {
        var wanted = Rules.Where(r => r.IsSelected).SelectMany(r => r.RuleIds).ToHashSet(StringComparer.Ordinal);
        return _ruleSet.Where(r => wanted.Contains(r.Id)).ToList();
    }

    private bool Write()
    {
        var result = _store.SaveAll(_ruleSet, _projectPath, _sharedPath);
        if (_keepSelected.Count == 0)
        {
            _keepSelected = Rules.Where(r => r.IsSelected).SelectMany(r => r.RuleIds).ToList();
        }

        RebuildRules();
        if (!result.Ok)
        {
            Status = StatusMessage.Error(string.Join("; ", result.Problems));
            return false;
        }

        var counts = FilterRuleStore.Partition(_ruleSet, IsProjectAvailable, IsSharedAvailable);
        var project = counts[RuleSource.Project].Count;
        var shared = counts[RuleSource.Shared].Count;
        Status = StatusMessage.Success($"Saved. {counts[RuleSource.Machine].Count} on this workstation"
            + (project > 0 ? $", {project} with the model" : string.Empty)
            + (shared > 0 ? $", {shared} shared" : string.Empty) + ".");
        return true;
    }

    private void Move(MoveDestination where)
    {
        var chosen = SelectedRules();
        if (chosen.Count == 0)
        {
            Status = StatusMessage.Error("Select a rule to move.");
            return;
        }

        if (!_ruleSet.Reorder(chosen.Select(r => r.Id), where))
        {
            Status = StatusMessage.Info("Already there.");
            return;
        }

        _keepSelected = chosen.Select(r => r.Id).ToList();
        Write();
    }

    // Say what happened in EVERY view, not only the ones that worked: each view gets a line in
    // the diagnostics, the status line gets the count and a pointer.
    private void ReportMany(int done, IReadOnlyList<ViewReport> reports)
    {
        var skipped = reports.Where(r => r.Why.Length > 0).ToList();
        foreach (var report in reports)
        {
            _log.Record("FEAT-11", $"{report.View}: {(report.Why.Length > 0 ? report.Why : $"isolated {report.Count} element(s)")}");
        }

        if (done == 0)
        {
            Status = StatusMessage.Error("Nothing was isolated. " + (skipped.Count == 1
                ? skipped[0].Why
                : $"None of the {Plural.Of(reports.Count, "view")} could take it -- press Diagnostics for the reason on each."));
            return;
        }

        var total = reports.Where(r => r.Why.Length == 0).Sum(r => r.Count);
        var message = $"Isolated in {Plural.Of(done, "view")}, {Plural.Of(total, "element")} in all";
        Status = skipped.Count > 0
            ? StatusMessage.Info($"{message}. {Plural.Of(skipped.Count, "view")} skipped -- press Diagnostics for which and why")
            : StatusMessage.Success(message);
    }

    // The view is hiding some of the matches: not a failure (a view-scoped collector answered
    // the question it was asked), but "18 matched" when the model holds 24 reads as a lie.
    private string Hidden(RuleOutcome outcome, string tag)
    {
        var sentence = MatchGap.Describe(outcome.Count, outcome.InModel);
        if (sentence.Length > 0)
        {
            _log.Record(tag, sentence);
        }

        return sentence;
    }

    private DocumentKey RequireDocument() =>
        _document ?? throw new InvalidOperationException("Open a project, then press Re-read model.");

    private Task WithRule(string what, Func<DocumentKey, FilterRule, Task> work) => Run(what, async () =>
    {
        var problems = Validate();
        if (problems.Count > 0)
        {
            Status = StatusMessage.Error(problems[0]);
            return;
        }

        await work(RequireDocument(), CurrentRule()).ConfigureAwait(true);
    });

    private async Task Run(string what, Func<Task> work)
    {
        IsBusy = true;
        try
        {
            await work().ConfigureAwait(true);
        }
        catch (ModelChangedException ex)
        {
            Status = StatusMessage.Error(ex.Message);
            _log.Record("UI", $"{what}: the active model changed");
            await ReadModelCommand.ExecuteAsync(null).ConfigureAwait(true);
        }
#pragma warning disable CA1031 // Show every failure in the window; an exception escaping an async command would reach Revit.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"Filter View Manager: {what} failed", ex);
            _log.Record("UI", $"{what} failed: {ex.Message}");
            Status = StatusMessage.Error(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }
}
