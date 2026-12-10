using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Windows.Data;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Filters.Parameters;
using AnonGee.Features.Filters.Shared;
using AnonGee.Revit.Documents;
using AnonGee.UI.Lists;
using AnonGee.UI.Status;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnonGee.Features.Filters.FilterParameter;

/// <summary>
/// One and Multi Filter Parameter: pick categories, filter their elements by parameter
/// conditions, then edit a parameter on the ticked matches. One mode has a single condition
/// and a single edit; Multi adds rows and All / Any.
/// </summary>
public sealed partial class FilterParameterViewModel : ObservableObject
{
    private readonly IFilterParameterRepository _repository;
    private readonly ObservableCollection<PreviewRow> _rows = [];
    private DocumentKey? _document;
    private bool _filterAppliedOnce;
    private List<long> _filteredIds = [];
    private bool _quiet;

    /// <summary>Creates the view model for <paramref name="mode"/>.</summary>
    public FilterParameterViewModel(FilterParameterMode mode, IFilterParameterRepository repository)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        Mode = mode;
        Rows = new ReadOnlyObservableCollection<PreviewRow>(_rows);
        RowsView = CollectionViewSource.GetDefaultView(Rows);
        RowsView.Filter = row => ((PreviewRow)row).InFilter;
        Conditions.Add(NewCondition());
        Edits.Add(NewEdit());
    }

    /// <summary>Raised when the window should close (Multi closes after Select in Revit).</summary>
    public event EventHandler? CloseRequested;

    /// <summary>One or Multi.</summary>
    public FilterParameterMode Mode { get; }

    /// <summary>Multi mode: rows can be added and removed, and All / Any shows.</summary>
    public bool IsMulti => Mode == FilterParameterMode.Multi;

    /// <summary>The tool name, also the window title.</summary>
    public string Title => IsMulti ? "Multi Filter Parameter" : "One Filter Parameter";

    /// <summary>The scope's categories.</summary>
    public CheckList<string> Categories { get; } = new();

    /// <summary>Parameters common to the loaded elements: the condition choices.</summary>
    public ObservableCollection<string> Parameters { get; } = [];

    /// <summary>Writable parameters common to the filtered elements: the edit choices.</summary>
    public ObservableCollection<string> EditParameters { get; } = [];

    /// <summary>The filter conditions (always one in One mode).</summary>
    public ObservableCollection<ConditionRow> Conditions { get; } = [];

    /// <summary>The edits (always one in One mode).</summary>
    public ObservableCollection<EditRow> Edits { get; } = [];

    /// <summary>Every loaded element.</summary>
    public ReadOnlyObservableCollection<PreviewRow> Rows { get; }

    /// <summary>The rows that pass the filter.</summary>
    public ICollectionView RowsView { get; }

    /// <summary>Scope.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWholeModel), nameof(IsActiveView), nameof(IsSelection))]
    private ElementScope _scope = ElementScope.WholeModel;

    /// <summary>Multi: every condition must hold (otherwise any).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MatchAny))]
    private bool _matchAll = true;

    /// <summary>"12 elements - 12 checked" under the grid.</summary>
    [ObservableProperty]
    private string _previewInfo = "0 elements loaded";

    /// <summary>The status line.</summary>
    [ObservableProperty]
    private StatusMessage _status = StatusMessage.Info("Ready");

    /// <summary>A call to Revit is running.</summary>
    [ObservableProperty]
    private bool _isBusy;

    /// <summary>Radio binding for the whole model scope.</summary>
    public bool IsWholeModel
    {
        get => Scope == ElementScope.WholeModel;
        set => SetScope(value, ElementScope.WholeModel);
    }

    /// <summary>Radio binding for the active view scope.</summary>
    public bool IsActiveView
    {
        get => Scope == ElementScope.ActiveView;
        set => SetScope(value, ElementScope.ActiveView);
    }

    /// <summary>Radio binding for the selection scope.</summary>
    public bool IsSelection
    {
        get => Scope == ElementScope.Selection;
        set => SetScope(value, ElementScope.Selection);
    }

    /// <summary>Radio binding for Any.</summary>
    public bool MatchAny
    {
        get => !MatchAll;
        set => MatchAll = !value;
    }

    /// <summary>Reads the scope's categories.</summary>
    [RelayCommand]
    private Task LoadCategoriesAsync() => Guard("loading categories", async () =>
    {
        var names = await _repository.CategoriesAsync(Scope).ConfigureAwait(true);
        Categories.Reset(names.Select(n => new SelectableItem<string>(n, n)), keepOrder: true);
        Status = names.Count == 0
            ? StatusMessage.Error("No categories found in this scope.")
            : StatusMessage.Info($"{names.Count} categories. Tick some, then Load Parameters.");
    });

    /// <summary>Loads the ticked categories' elements and their common parameters.</summary>
    [RelayCommand]
    private Task LoadParametersAsync() => Guard("loading elements", async () =>
    {
        var picked = Categories.CheckedValues;
        if (picked.Count == 0)
        {
            Status = StatusMessage.Error("Please select at least one category.");
            return;
        }

        Status = StatusMessage.Info("Loading elements...");
        var snapshot = await _repository.LoadAsync(Scope, picked).ConfigureAwait(true);
        if (snapshot.Elements.Count == 0)
        {
            Status = StatusMessage.Error("No elements found in selected categories.");
            return;
        }

        _document = snapshot.Document;
        _filterAppliedOnce = false;
        _filteredIds = [];
        _quiet = true;
        try
        {
            Replace(Parameters, snapshot.Parameters);
            EditParameters.Clear();
            Conditions.Clear();
            Conditions.Add(NewCondition());
            Edits.Clear();
            Edits.Add(NewEdit());
            _rows.Clear();
            foreach (var element in snapshot.Elements)
            {
                var row = new PreviewRow(element);
                row.PropertyChanged += OnRowChanged;
                _rows.Add(row);
            }
        }
        finally
        {
            _quiet = false;
        }

        RefreshRows();
        Status = StatusMessage.Info($"Loaded {snapshot.Parameters.Count} parameters from {snapshot.Elements.Count} elements.");
    });

    /// <summary>Filters the loaded elements by the conditions and offers the edit parameters.</summary>
    [RelayCommand]
    private Task ApplyFilterAsync() => Guard("applying the filter", async () =>
    {
        if (_document is null || _rows.Count == 0)
        {
            Status = StatusMessage.Error("Please load parameters first.");
            return;
        }

        var active = Conditions.Where(c => !string.IsNullOrEmpty(c.Parameter)).ToList();
        if (active.Count == 0)
        {
            Status = StatusMessage.Error("Please select a parameter.");
            return;
        }

        Status = StatusMessage.Info("Applying filter...");

        // Read fresh: the model may have changed since the parameter was picked.
        var ids = _rows.Select(r => r.Id).ToList();
        foreach (var condition in active)
        {
            condition.Column = await _repository.ReadColumnAsync(_document, ids, condition.Parameter!).ConfigureAwait(true);
        }

        _filterAppliedOnce = true;
        RunFilter();
        var matched = _rows.Where(r => r.InFilter).Select(r => r.Id).ToList();
        _filteredIds = matched;
        if (matched.Count == 0)
        {
            EditParameters.Clear();
            Status = StatusMessage.Error("No elements match the filter. Try different values.");
            return;
        }

        var editable = await _repository.CommonParametersAsync(_document, matched, writableOnly: true).ConfigureAwait(true);
        Replace(EditParameters, editable);
        foreach (var edit in Edits.Where(e => e.Parameter is not null && !editable.Contains(e.Parameter)))
        {
            edit.Parameter = null;
        }

        if (!IsMulti && Edits[0].Parameter is null && editable.Count > 0)
        {
            Edits[0].Parameter = editable[0];
        }

        Status = StatusMessage.Success($"Filtered: {matched.Count} elements.");
    });

    /// <summary>Writes the edits to the ticked rows that pass the filter.</summary>
    [RelayCommand]
    private Task ExecuteAsync() => Guard("editing", async () =>
    {
        if (_document is null || !_filterAppliedOnce || _filteredIds.Count == 0)
        {
            Status = StatusMessage.Error("Apply filter first.");
            return;
        }

        var edits = Edits.Where(e => !string.IsNullOrEmpty(e.Parameter)).Select(e => e.ToEdit()).ToList();
        if (edits.Count == 0)
        {
            Status = StatusMessage.Error("Choose a parameter to edit.");
            return;
        }

        var targets = CheckedMatches();
        if (targets.Count == 0)
        {
            Status = StatusMessage.Error("No rows are checked - tick the rows to edit.");
            return;
        }

        Status = StatusMessage.Info($"Modifying {targets.Count} checked element(s)...");
        var outcome = await _repository.EditAsync(_document, targets, edits, $"AnonGee · {Title}").ConfigureAwait(true);
        foreach (var error in outcome.Errors)
        {
            FileLog.Info($"{Title}: {error}");
        }

        await RereadAsync().ConfigureAwait(true);
        if (outcome.Modified > 0)
        {
            var partial = outcome.Errors.Count > 0 ? $" ({outcome.Errors.Count} partial errors)" : string.Empty;
            Status = StatusMessage.Success($"Modified {outcome.Modified} elements.{partial}");
        }
        else
        {
            var shown = string.Join("; ", outcome.Errors.Take(3));
            Status = StatusMessage.Error($"No elements modified. Errors: {shown}");
        }
    });

    /// <summary>Puts the ticked matches into Revit's selection (Multi then closes).</summary>
    [RelayCommand]
    private Task SelectInRevitAsync() => Guard("selecting", async () =>
    {
        var targets = CheckedMatches();
        if (_document is null || targets.Count == 0)
        {
            Status = StatusMessage.Error("No rows are checked.");
            return;
        }

        var count = await _repository.SelectAsync(_document, targets).ConfigureAwait(true);
        Status = StatusMessage.Success($"Selected {count} checked element(s) in Revit");
        if (IsMulti)
        {
            CloseRequested?.Invoke(this, EventArgs.Empty);
        }
    });

    /// <summary>Re-reads the value lists of the chosen parameters. Keeps operators, values, filter and ticks.</summary>
    [RelayCommand]
    private Task RefreshAsync() => Guard("refreshing", async () =>
    {
        if (_document is null || _rows.Count == 0)
        {
            Status = StatusMessage.Error("Load parameters first.");
            return;
        }

        await RereadAsync().ConfigureAwait(true);
        Status = StatusMessage.Info("Value lists refreshed");
    });

    /// <summary>Multi: adds a condition row.</summary>
    [RelayCommand]
    private void AddCondition() => Conditions.Add(NewCondition());

    /// <summary>Multi: removes a condition row (the last one stays).</summary>
    [RelayCommand]
    private void RemoveCondition(ConditionRow? row)
    {
        if (row is not null && Conditions.Count > 1)
        {
            Conditions.Remove(row);
            LiveFilter();
        }
    }

    /// <summary>Multi: adds an edit row.</summary>
    [RelayCommand]
    private void AddEdit() => Edits.Add(NewEdit());

    /// <summary>Multi: removes an edit row (the last one stays).</summary>
    [RelayCommand]
    private void RemoveEdit(EditRow? row)
    {
        if (row is not null && Edits.Count > 1)
        {
            Edits.Remove(row);
        }
    }

    /// <summary>Ticks every shown row.</summary>
    [RelayCommand]
    private void CheckAllRows() => SetShownChecks(true);

    /// <summary>Unticks every shown row.</summary>
    [RelayCommand]
    private void ClearRows() => SetShownChecks(false);

    partial void OnScopeChanged(ElementScope value) => LoadCategoriesCommand.Execute(null);

    partial void OnMatchAllChanged(bool value) => LiveFilter();

    private void SetScope(bool isChecked, ElementScope scope)
    {
        if (isChecked)
        {
            Scope = scope;
        }
    }

    private ConditionRow NewCondition() => new((row, parameter) => _ = OnConditionParameterAsync(row, parameter), LiveFilter);

    private EditRow NewEdit() => new((row, parameter) => _ = OnEditParameterAsync(row, parameter), UpdateEditPreview);

    private async Task OnConditionParameterAsync(ConditionRow row, string? parameter)
    {
        var version = ++row.Version;
        row.Column = null;
        if (_document is null || string.IsNullOrEmpty(parameter))
        {
            return;
        }

        await Guard("reading the parameter", async () =>
        {
            var column = await _repository.ReadColumnAsync(_document, _rows.Select(r => r.Id).ToList(), parameter).ConfigureAwait(true);
            if (version != row.Version)
            {
                return; // The user picked another parameter while this one was read.
            }

            row.Column = column;
            Replace(row.Operators, ParameterFilter.OperatorsFor(column.Numeric));
            row.Operator = row.Operators[0];
            Replace(row.Values, column.Values);
            if (!IsMulti)
            {
                foreach (var preview in _rows)
                {
                    preview.FilterValue = column.Samples.GetValueOrDefault(preview.Id)?.Text ?? "-";
                }
            }

            LiveFilter();
        }).ConfigureAwait(true);
    }

    private async Task OnEditParameterAsync(EditRow row, string? parameter)
    {
        var version = ++row.Version;
        row.Column = null;
        if (_document is null || string.IsNullOrEmpty(parameter))
        {
            UpdateEditPreview();
            return;
        }

        await Guard("reading the parameter", async () =>
        {
            var column = await _repository.ReadColumnAsync(_document, _rows.Select(r => r.Id).ToList(), parameter).ConfigureAwait(true);
            if (version != row.Version)
            {
                return;
            }

            row.Column = column;
            Replace(row.Values, EditValues(column));
            UpdateEditPreview();
        }).ConfigureAwait(true);
    }

    // The live filter, after the first Apply Filter: until then changing the parameter would
    // wipe the grid before the user is ready. Values come from the columns already read, so
    // no trip to Revit per keystroke (Python needed a 300 ms debounce for that trip).
    private void LiveFilter()
    {
        if (_quiet || !_filterAppliedOnce)
        {
            return;
        }

        RunFilter();
        _filteredIds = _rows.Where(r => r.InFilter).Select(r => r.Id).ToList();
    }

    private void RunFilter()
    {
        var active = Conditions.Where(c => !string.IsNullOrEmpty(c.Parameter)).ToList();
        var lookups = active.Where(c => c.Column is not null)
            .GroupBy(c => c.Parameter!, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First().Column!.ValueToNumber, StringComparer.Ordinal);
        _quiet = true;
        try
        {
            foreach (var row in _rows)
            {
                var matched = active.Count == 0 || ParameterFilter.MatchesAll(
                    active.Select(c => c.ToCondition()).ToList(),
                    name => active.FirstOrDefault(c => c.Parameter == name)?.Column?.Samples.GetValueOrDefault(row.Id),
                    MatchAll,
                    lookups);
                row.InFilter = matched;
                row.IsChecked = matched;
            }
        }
        finally
        {
            _quiet = false;
        }

        RefreshRows();
    }

    private void UpdateEditPreview()
    {
        if (_quiet || IsMulti)
        {
            return;
        }

        var edit = Edits[0];
        foreach (var row in _rows)
        {
            if (edit.Column is null)
            {
                row.EditPreview = string.Empty;
                continue;
            }

            if (!row.IsChecked)
            {
                row.EditPreview = "(skip)";
                continue;
            }

            var sample = edit.Column.Samples.GetValueOrDefault(row.Id);
            row.EditPreview = sample is null ? "N/A" : ParameterEdit.Preview(sample.Text, edit.Operation, edit.Value, edit.Replacement);
        }
    }

    private async Task RereadAsync()
    {
        if (_document is null)
        {
            return;
        }

        var ids = _rows.Select(r => r.Id).ToList();
        foreach (var condition in Conditions.Where(c => !string.IsNullOrEmpty(c.Parameter)))
        {
            condition.Column = await _repository.ReadColumnAsync(_document, ids, condition.Parameter!).ConfigureAwait(true);
            Replace(condition.Values, condition.Column.Values);
            if (!IsMulti)
            {
                foreach (var row in _rows)
                {
                    row.FilterValue = condition.Column.Samples.GetValueOrDefault(row.Id)?.Text ?? "-";
                }
            }
        }

        foreach (var edit in Edits.Where(e => !string.IsNullOrEmpty(e.Parameter)))
        {
            edit.Column = await _repository.ReadColumnAsync(_document, ids, edit.Parameter!).ConfigureAwait(true);
            Replace(edit.Values, EditValues(edit.Column));
        }

        UpdateEditPreview();
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_quiet || e.PropertyName != nameof(PreviewRow.IsChecked))
        {
            return;
        }

        UpdateEditPreview();
        UpdateInfo();
    }

    private void SetShownChecks(bool value)
    {
        _quiet = true;
        try
        {
            foreach (var row in _rows.Where(r => r.InFilter))
            {
                row.IsChecked = value;
            }
        }
        finally
        {
            _quiet = false;
        }

        UpdateEditPreview();
        UpdateInfo();
    }

    private void RefreshRows()
    {
        RowsView.Refresh();
        UpdateEditPreview();
        UpdateInfo();
    }

    private void UpdateInfo()
    {
        var total = _rows.Count;
        var visible = _rows.Count(r => r.InFilter);
        var ticked = _rows.Count(r => r.InFilter && r.IsChecked);
        var head = visible == total
            ? string.Create(CultureInfo.InvariantCulture, $"{total} elements")
            : string.Create(CultureInfo.InvariantCulture, $"{visible} / {total} matched");
        PreviewInfo = string.Create(CultureInfo.InvariantCulture, $"{head}  -  {ticked} checked");
    }

    private List<long> CheckedMatches() => _rows.Where(r => r.InFilter && r.IsChecked).Select(r => r.Id).ToList();

    private static void Replace(ObservableCollection<string> target, IEnumerable<string> items)
    {
        target.Clear();
        foreach (var item in items)
        {
            target.Add(item);
        }
    }

    // The edit drop-down offers the values of the filtered elements, as Python's did; the
    // column itself covers every row so the preview can show them all.
    private IEnumerable<string> EditValues(ParameterColumn column)
    {
        var filtered = _filteredIds.ToHashSet();
        return column.Samples
            .Where(p => p.Value is not null && (filtered.Count == 0 || filtered.Contains(p.Key)))
            .Select(p => p.Value!.Text)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal);
    }

    private async Task Guard(string what, Func<Task> work)
    {
        IsBusy = true;
        try
        {
            await work().ConfigureAwait(true);
        }
        catch (ModelChangedException ex)
        {
            Status = StatusMessage.Error(ex.Message);
        }
#pragma warning disable CA1031 // Show every failure in the window; an exception escaping an async command would reach Revit.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"{Title}: {what} failed", ex);
            Status = StatusMessage.Error(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }
}
