using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Windows.Data;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Filters.Combine;
using AnonGee.Features.Filters.Shared;
using AnonGee.Revit.Documents;
using AnonGee.UI.Lists;
using AnonGee.UI.Status;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnonGee.Features.Filters.ParameterCombine;

/// <summary>One element in the preview grid.</summary>
public sealed partial class CombineRow : ObservableObject
{
    /// <summary>Creates a row.</summary>
    public CombineRow(CombineElement element) => Element = element ?? throw new ArgumentNullException(nameof(element));

    /// <summary>The element's values.</summary>
    public CombineElement Element { get; }

    /// <summary>Element id, as the grid shows it.</summary>
    public string Id => Element.Id.ToString(CultureInfo.InvariantCulture);

    /// <summary>Family name.</summary>
    public string Family => Element.Family;

    /// <summary>Type name.</summary>
    public string Type => Element.Type;

    /// <summary>Ticked rows are written by Apply.</summary>
    [ObservableProperty]
    private bool _apply = true;

    /// <summary>What Apply would write, or why it cannot.</summary>
    [ObservableProperty]
    private CombinePreview _preview = new(string.Empty, true);
}

/// <summary>
/// Parameter Combine: load elements (by scope and category, or picked in the view), build a
/// value for a target parameter by formula, find and replace, prefix / suffix or sequence,
/// preview it per element, then write the ticked rows in one transaction.
/// </summary>
public sealed partial class ParameterCombineViewModel : ObservableObject
{
    private readonly ICombineRepository _repository;
    private readonly ObservableCollection<CombineRow> _rows = [];
    private DocumentKey? _document;
    private bool _quiet;

    /// <summary>Creates the view model.</summary>
    public ParameterCombineViewModel(ICombineRepository repository)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        Rows = new ReadOnlyObservableCollection<CombineRow>(_rows);
        RowsView = CollectionViewSource.GetDefaultView(Rows);
        RowsView.Filter = Shows;
    }

    /// <summary>The window title.</summary>
    public string Title { get; } = "Parameter Combination";

    /// <summary>The scope's model categories.</summary>
    public CheckList<string> Categories { get; } = new();

    /// <summary>Writable parameters every loaded element has.</summary>
    public ObservableCollection<string> Targets { get; } = [];

    /// <summary>Parameters every loaded element has: what a formula can use.</summary>
    public ObservableCollection<string> Sources { get; } = [];

    /// <summary>Output text cases.</summary>
    public IReadOnlyList<string> TextCases { get; } = ParameterCombination.TextCases;

    /// <summary>The loaded elements.</summary>
    public ReadOnlyObservableCollection<CombineRow> Rows { get; }

    /// <summary>The rows the grid filter lets through.</summary>
    public ICollectionView RowsView { get; }

    /// <summary>Scope of the category list: active view (default) or whole model.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsActiveView), nameof(IsWholeModel))]
    private ElementScope _scope = ElementScope.ActiveView;

    /// <summary>The parameter written.</summary>
    [ObservableProperty]
    private string? _target;

    /// <summary>Output text case.</summary>
    [ObservableProperty]
    private string _textCase = ParameterCombination.TextCases[0];

    /// <summary>The operation.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFormula), nameof(IsFindReplace), nameof(IsAffix), nameof(IsSequence))]
    private CombineMode _mode = CombineMode.Formula;

    /// <summary>Formula: text with {Parameter} tokens.</summary>
    [ObservableProperty]
    private string _formula = string.Empty;

    /// <summary>Formula: evaluate the maths between quoted literals.</summary>
    [ObservableProperty]
    private bool _evaluateMath;

    /// <summary>Formula: the parameter the Insert button adds.</summary>
    [ObservableProperty]
    private string? _selectedSource;

    /// <summary>Find &amp; Replace: text to find.</summary>
    [ObservableProperty]
    private string _find = string.Empty;

    /// <summary>Find &amp; Replace: replacement.</summary>
    [ObservableProperty]
    private string _replace = string.Empty;

    /// <summary>Prefix / Suffix: prefix.</summary>
    [ObservableProperty]
    private string _prefix = string.Empty;

    /// <summary>Prefix / Suffix: suffix.</summary>
    [ObservableProperty]
    private string _suffix = string.Empty;

    /// <summary>Sequence: start value.</summary>
    [ObservableProperty]
    private string _sequenceStart = string.Empty;

    /// <summary>Sequence: step.</summary>
    [ObservableProperty]
    private string _sequenceStep = "1";

    /// <summary>Filters the grid by id, family or type.</summary>
    [ObservableProperty]
    private string _gridFilter = string.Empty;

    /// <summary>The status line.</summary>
    [ObservableProperty]
    private StatusMessage _status = StatusMessage.Info("Tick categories to load, then Load Elements.");

    /// <summary>A call to Revit is running.</summary>
    [ObservableProperty]
    private bool _isBusy;

    /// <summary>Radio binding.</summary>
    public bool IsActiveView
    {
        get => Scope == ElementScope.ActiveView;
        set => SetScope(value, ElementScope.ActiveView);
    }

    /// <summary>Radio binding.</summary>
    public bool IsWholeModel
    {
        get => Scope == ElementScope.WholeModel;
        set => SetScope(value, ElementScope.WholeModel);
    }

    /// <summary>Radio binding.</summary>
    public bool IsFormula
    {
        get => Mode == CombineMode.Formula;
        set => SetMode(value, CombineMode.Formula);
    }

    /// <summary>Radio binding.</summary>
    public bool IsFindReplace
    {
        get => Mode == CombineMode.FindReplace;
        set => SetMode(value, CombineMode.FindReplace);
    }

    /// <summary>Radio binding.</summary>
    public bool IsAffix
    {
        get => Mode == CombineMode.Affix;
        set => SetMode(value, CombineMode.Affix);
    }

    /// <summary>Radio binding.</summary>
    public bool IsSequence
    {
        get => Mode == CombineMode.Sequence;
        set => SetMode(value, CombineMode.Sequence);
    }

    /// <summary>Sources whose name contains <paramref name="partial"/> (case-insensitive), for the formula suggestions.</summary>
    public IReadOnlyList<string> Suggest(string partial) =>
        Sources.Where(s => partial.Length == 0 || s.Contains(partial, StringComparison.OrdinalIgnoreCase)).ToList();

    /// <summary>Reads the scope's categories.</summary>
    [RelayCommand]
    private Task LoadCategoriesAsync() => Guard("reading categories", async () =>
    {
        var names = await _repository.CategoriesAsync(Scope).ConfigureAwait(true);
        Categories.Reset(names.Select(n => new SelectableItem<string>(n, n)), keepOrder: true);
        Status = names.Count == 0
            ? StatusMessage.Error("No model categories found in this scope.")
            : StatusMessage.Info("Tick categories to load, then Load Elements.");
    });

    /// <summary>Loads the ticked categories' elements.</summary>
    [RelayCommand]
    private Task LoadElementsAsync() => Guard("loading elements", async () =>
    {
        var picked = Categories.CheckedValues;
        if (picked.Count == 0)
        {
            Status = StatusMessage.Error("Select at least one category.");
            return;
        }

        Show(await _repository.LoadAsync(Scope, picked).ConfigureAwait(true), "No elements found in the selected categories.");
    });

    /// <summary>Picks elements in the active view instead.</summary>
    [RelayCommand]
    private Task PickInViewAsync() => Guard("picking elements", async () =>
    {
        Status = StatusMessage.Info("Pick elements in the view, then click Finish (Esc to cancel).");
        Show(await _repository.PickAsync().ConfigureAwait(true), "Nothing was picked.");
    });

    /// <summary>Ticks every row the grid shows.</summary>
    [RelayCommand]
    private void SelectAll() => SetApply(RowsView.Cast<CombineRow>(), true);

    /// <summary>Unticks every row the grid shows.</summary>
    [RelayCommand]
    private void SelectNone() => SetApply(RowsView.Cast<CombineRow>(), false);

    /// <summary>Writes the ticked previews into the target parameter.</summary>
    [RelayCommand]
    private Task ApplyAsync() => Guard("applying", async () =>
    {
        if (_document is null || _rows.Count == 0)
        {
            Status = StatusMessage.Error("Load elements first.");
            return;
        }

        if (string.IsNullOrEmpty(Target))
        {
            Status = StatusMessage.Error("Please select a target parameter.");
            return;
        }

        var ticked = _rows.Where(r => r.Apply).ToList();
        if (ticked.Count == 0)
        {
            Status = StatusMessage.Error("No rows are ticked.");
            return;
        }

        var problem = ParameterCombination.CheckBeforeApply(
            ticked.Select(r => (r.Element.Id, r.Preview, r.Element.Values.GetValueOrDefault(Target))).ToList());
        if (problem is not null)
        {
            Status = StatusMessage.Error(problem);
            return;
        }

        var outcome = await _repository.ApplyAsync(_document, Target, ticked.Select(r => (r.Element.Id, r.Preview.Text)).ToList()).ConfigureAwait(true);
        foreach (var failure in outcome.Failures)
        {
            FileLog.Info($"{Title}: {failure}");
        }

        Show(await _repository.RereadAsync(_document, _rows.Select(r => r.Element.Id).ToList()).ConfigureAwait(true), "The elements are gone from the model.");
        Status = outcome.Failures.Count == 0
            ? StatusMessage.Success($"Applied to {outcome.Written} element(s).")
            : StatusMessage.Error($"Changes applied to {outcome.Written}, but {outcome.Failures.Count} failed: {outcome.Failures[0]}");
    });

    partial void OnScopeChanged(ElementScope value) => LoadCategoriesCommand.Execute(null);

    partial void OnTargetChanged(string? value) => UpdatePreviews();

    partial void OnTextCaseChanged(string value) => UpdatePreviews();

    partial void OnModeChanged(CombineMode value) => UpdatePreviews();

    partial void OnFormulaChanged(string value) => UpdatePreviews();

    partial void OnEvaluateMathChanged(bool value) => UpdatePreviews();

    partial void OnFindChanged(string value) => UpdatePreviews();

    partial void OnReplaceChanged(string value) => UpdatePreviews();

    partial void OnPrefixChanged(string value) => UpdatePreviews();

    partial void OnSuffixChanged(string value) => UpdatePreviews();

    partial void OnSequenceStartChanged(string value) => UpdatePreviews();

    partial void OnSequenceStepChanged(string value) => UpdatePreviews();

    partial void OnGridFilterChanged(string value) => RowsView.Refresh();

    private void SetScope(bool isChecked, ElementScope scope)
    {
        if (isChecked)
        {
            Scope = scope;
        }
    }

    private void SetMode(bool isChecked, CombineMode mode)
    {
        if (isChecked)
        {
            Mode = mode;
        }
    }

    private void Show(CombineSnapshot snapshot, string whenEmpty)
    {
        if (snapshot.Elements.Count == 0)
        {
            Status = StatusMessage.Error(whenEmpty);
            return;
        }

        _document = snapshot.Document;
        _quiet = true;
        try
        {
            var target = Target;
            var source = SelectedSource;
            Fill(Targets, snapshot.Targets);
            Fill(Sources, snapshot.Sources);
            Target = target is not null && snapshot.Targets.Contains(target) ? target : (snapshot.Targets.Count > 0 ? snapshot.Targets[0] : null);
            SelectedSource = source is not null && snapshot.Sources.Contains(source) ? source : (snapshot.Sources.Count > 0 ? snapshot.Sources[0] : null);
            var ticks = _rows.ToDictionary(r => r.Element.Id, r => r.Apply);
            foreach (var row in _rows)
            {
                row.PropertyChanged -= OnRowChanged;
            }

            _rows.Clear();
            foreach (var element in snapshot.Elements)
            {
                var row = new CombineRow(element) { Apply = ticks.GetValueOrDefault(element.Id, true) };
                row.PropertyChanged += OnRowChanged;
                _rows.Add(row);
            }
        }
        finally
        {
            _quiet = false;
        }

        UpdatePreviews();
        Status = StatusMessage.Info($"{snapshot.Elements.Count} element(s) loaded. Choose a target and an operation.");
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        // Ticks decide the sequence numbering, so a tick re-runs the preview.
        if (!_quiet && e.PropertyName == nameof(CombineRow.Apply))
        {
            UpdatePreviews();
        }
    }

    private void SetApply(IEnumerable<CombineRow> rows, bool value)
    {
        _quiet = true;
        try
        {
            foreach (var row in rows.ToList())
            {
                row.Apply = value;
            }
        }
        finally
        {
            _quiet = false;
        }

        UpdatePreviews();
    }

    /// <summary>Flips the tick of <paramref name="rows"/> together, following the first.</summary>
    public void Toggle(IReadOnlyList<CombineRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Count > 0)
        {
            SetApply(rows, !rows[0].Apply);
        }
    }

    private void UpdatePreviews()
    {
        if (_quiet || _rows.Count == 0 || string.IsNullOrEmpty(Target))
        {
            return;
        }

        var settings = new CombineSettings(Target, Mode, TextCase, Formula, EvaluateMath, Find, Replace, Prefix, Suffix, SequenceStart, SequenceStep);
        var previews = ParameterCombination.Preview(_rows.Select(r => r.Element.Values).ToList(), _rows.Select(r => r.Apply).ToList(), settings);
        for (var i = 0; i < _rows.Count; i++)
        {
            _rows[i].Preview = previews[i];
        }
    }

    private bool Shows(object item)
    {
        if (GridFilter.Length == 0 || item is not CombineRow row)
        {
            return true;
        }

        return row.Id.Contains(GridFilter, StringComparison.OrdinalIgnoreCase)
            || row.Family.Contains(GridFilter, StringComparison.OrdinalIgnoreCase)
            || row.Type.Contains(GridFilter, StringComparison.OrdinalIgnoreCase);
    }

    private static void Fill(ObservableCollection<string> target, IEnumerable<string> items)
    {
        target.Clear();
        foreach (var item in items)
        {
            target.Add(item);
        }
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
