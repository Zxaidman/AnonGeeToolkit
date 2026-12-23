using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using AnonGee.Core.Bulk;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnonGee.UI.Bulk;

/// <summary>One editable condition: "Field Operator Value". The base of a rule row.</summary>
public partial class BulkConditionRow : ObservableObject
{
    private readonly string _startField;

    /// <summary>Creates a row testing Category (rule rows start there).</summary>
    public BulkConditionRow()
        : this(ElementFacts.CategoryField)
    {
    }

    /// <summary>Creates a row that starts on <paramref name="field"/>; empty leaves the field for the user to pick.</summary>
    public BulkConditionRow(string field)
    {
        _startField = field ?? string.Empty;
        _field = _startField;
    }

    /// <summary>Name, Category, Level, or a parameter name.</summary>
    [ObservableProperty]
    private string _field;

    /// <summary>How to compare.</summary>
    [ObservableProperty]
    private ConditionOperator _operator = ConditionOperator.Equals;

    /// <summary>What to compare with.</summary>
    [ObservableProperty]
    private string _value = string.Empty;

    /// <summary>True when the row tests nothing yet: no field, or no value for an operator that needs one.</summary>
    public bool IsBlank => string.IsNullOrWhiteSpace(Field)
        || (Operator is not (ConditionOperator.HasValue or ConditionOperator.IsEmpty) && string.IsNullOrWhiteSpace(Value));

    /// <summary>The condition, or none for a blank row.</summary>
    public IReadOnlyList<ElementCondition> Conditions =>
        IsBlank ? [] : [new ElementCondition(Field.Trim(), Operator, Value)];

    /// <summary>Resets the row to blank.</summary>
    public void Clear()
    {
        Field = _startField;
        Operator = ConditionOperator.Equals;
        Value = string.Empty;
    }

    /// <summary>The fields <paramref name="rows"/> test that are not in <paramref name="builtIn"/>: the parameters to read.</summary>
    public static IReadOnlyCollection<string> ParameterFields(IEnumerable<BulkConditionRow> rows, IReadOnlySet<string> builtIn)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(builtIn);
        return rows.Where(r => !r.IsBlank)
            .Select(r => r.Field.Trim())
            .Where(f => f.Length > 0 && !builtIn.Contains(f))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}

/// <summary>
/// The "Where" conditions of a Bulk tool (Parameter Edit), shown by
/// <see cref="BulkConditionListView"/>: only elements that pass are worked on.
/// </summary>
public sealed partial class BulkConditionList : ObservableObject
{
    /// <summary>Creates the list with one blank row (which tests nothing). Rows start with no field picked.</summary>
    public BulkConditionList()
    {
        Rows.CollectionChanged += OnRowsChanged;
        Rows.Add(NewRow());
    }

    /// <summary>Raised when a row changes, a row is added or removed, or All / Any changes.</summary>
    public event EventHandler? Changed;

    /// <summary>The condition rows.</summary>
    public ObservableCollection<BulkConditionRow> Rows { get; } = [];

    /// <summary>Fields a condition can test, for the field drop-down (it also accepts typed parameter names).</summary>
    [ObservableProperty]
    private IReadOnlyList<string> _fields = [ElementFacts.CategoryField, ElementFacts.LevelField, ElementFacts.NameField];

    /// <summary>True: every condition must pass. False: any one.</summary>
    [ObservableProperty]
    private bool _matchAll = true;

    /// <summary>Every operator, for the operator drop-down.</summary>
    public IReadOnlyList<ConditionOperator> Operators { get; } = Enum.GetValues<ConditionOperator>();

    /// <summary>The conditions of the non-blank rows.</summary>
    public IReadOnlyList<ElementCondition> Conditions => Rows.SelectMany(r => r.Conditions).ToList();

    /// <summary>The parameters the conditions read (not Name, Category or Level).</summary>
    public IReadOnlyCollection<string> ParameterFields(IReadOnlySet<string> builtIn) => BulkConditionRow.ParameterFields(Rows, builtIn);

    /// <summary>Adds a blank row.</summary>
    [RelayCommand]
    private void Add() => Rows.Add(NewRow());

    /// <summary>True with two or more rows: All / Any then matters and is shown.</summary>
    public bool HasSeveral => Rows.Count > 1;

    /// <summary>Replaces the rows with <paramref name="conditions"/> (one blank row when none), as when a window reopens.</summary>
    public void Load(IEnumerable<ElementCondition> conditions, bool matchAll)
    {
        ArgumentNullException.ThrowIfNull(conditions);
        while (Rows.Count > 0)
        {
            Rows.RemoveAt(Rows.Count - 1); // Not Clear(): a reset reports no old rows to unhook.
        }
        foreach (var c in conditions)
        {
            Rows.Add(new BulkConditionRow(string.Empty) { Field = c.Field, Operator = c.Operator, Value = c.Value });
        }

        if (Rows.Count == 0)
        {
            Rows.Add(NewRow());
        }

        MatchAll = matchAll;
    }

    private static BulkConditionRow NewRow() => new(string.Empty);

    /// <summary>Removes <paramref name="row"/>; the last row is cleared instead, so there is always one.</summary>
    [RelayCommand]
    private void Remove(BulkConditionRow? row)
    {
        if (row is null)
        {
            return;
        }

        if (Rows.Count == 1)
        {
            row.Clear();
            return;
        }

        Rows.Remove(row);
    }

    partial void OnMatchAllChanged(bool value) => Changed?.Invoke(this, EventArgs.Empty);

    private void OnRowsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (BulkConditionRow row in e.OldItems ?? Array.Empty<BulkConditionRow>())
        {
            row.PropertyChanged -= OnRowChanged;
        }

        foreach (BulkConditionRow row in e.NewItems ?? Array.Empty<BulkConditionRow>())
        {
            row.PropertyChanged += OnRowChanged;
        }

        OnPropertyChanged(nameof(HasSeveral));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e) => Changed?.Invoke(this, EventArgs.Empty);
}
