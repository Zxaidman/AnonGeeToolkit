using System.Collections.ObjectModel;
using AnonGee.Core.Filters.Parameters;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AnonGee.Features.Filters.FilterParameter;

/// <summary>One element in the preview grid.</summary>
public sealed partial class PreviewRow : ObservableObject
{
    /// <summary>Creates a row for a loaded element.</summary>
    public PreviewRow(ElementListing element)
    {
        ArgumentNullException.ThrowIfNull(element);
        Id = element.Id;
        Family = element.Family;
        Type = element.Type;
    }

    /// <summary>Element id.</summary>
    public long Id { get; }

    /// <summary>Family name.</summary>
    public string Family { get; }

    /// <summary>Type name.</summary>
    public string Type { get; }

    /// <summary>Ticked: Execute and Select act on ticked rows that pass the filter.</summary>
    [ObservableProperty]
    private bool _isChecked = true;

    /// <summary>Passes the filter; rows that do not are hidden.</summary>
    [ObservableProperty]
    private bool _inFilter = true;

    /// <summary>The filter parameter's value on this element ("-" when it has none).</summary>
    [ObservableProperty]
    private string _filterValue = string.Empty;

    /// <summary>What the edit would make of the value.</summary>
    [ObservableProperty]
    private string _editPreview = string.Empty;
}

/// <summary>One "parameter / operator / value" condition.</summary>
public sealed partial class ConditionRow : ObservableObject
{
    private readonly Action<ConditionRow, string?> _parameterChanged;
    private readonly Action _changed;

    /// <summary>Creates a row that reports parameter changes and other changes to its owner.</summary>
    public ConditionRow(Action<ConditionRow, string?> parameterChanged, Action changed)
    {
        _parameterChanged = parameterChanged;
        _changed = changed;
    }

    /// <summary>The operators for the chosen parameter (text or numeric).</summary>
    public ObservableCollection<string> Operators { get; } = new(ParameterFilter.TextOperators);

    /// <summary>The chosen parameter's values on the loaded elements.</summary>
    public ObservableCollection<string> Values { get; } = [];

    /// <summary>The chosen parameter's values, read when it was chosen (null until then).</summary>
    public ParameterColumn? Column { get; set; }

    /// <summary>A counter that lets a late answer for an earlier parameter be ignored.</summary>
    public int Version { get; set; }

    /// <summary>The parameter compared.</summary>
    [ObservableProperty]
    private string? _parameter;

    /// <summary>The operator, in words.</summary>
    [ObservableProperty]
    private string _operator = ParameterFilter.TextOperators[0];

    /// <summary>The value, typed or picked.</summary>
    [ObservableProperty]
    private string _value = string.Empty;

    /// <summary>The condition as the filter reads it.</summary>
    public ParameterCondition ToCondition() => new(Parameter ?? string.Empty, Operator, Value);

    partial void OnParameterChanged(string? value) => _parameterChanged(this, value);

    partial void OnOperatorChanged(string value) => _changed();

    partial void OnValueChanged(string value) => _changed();
}

/// <summary>One "parameter / operation / value(s)" edit.</summary>
public sealed partial class EditRow : ObservableObject
{
    private readonly Action<EditRow, string?> _parameterChanged;
    private readonly Action _changed;

    /// <summary>Creates a row that reports parameter changes and other changes to its owner.</summary>
    public EditRow(Action<EditRow, string?> parameterChanged, Action changed)
    {
        _parameterChanged = parameterChanged;
        _changed = changed;
    }

    /// <summary>Set / Prefix / Suffix / Replace / Delete.</summary>
    public static IReadOnlyList<string> Operations => ParameterEdit.Operations;

    /// <summary>The chosen parameter's values on the filtered elements.</summary>
    public ObservableCollection<string> Values { get; } = [];

    /// <summary>The chosen parameter's values, read when it was chosen (null until then).</summary>
    public ParameterColumn? Column { get; set; }

    /// <summary>A counter that lets a late answer for an earlier parameter be ignored.</summary>
    public int Version { get; set; }

    /// <summary>The parameter written.</summary>
    [ObservableProperty]
    private string? _parameter;

    /// <summary>The operation.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsReplace), nameof(IsValueEnabled))]
    private string _operation = ParameterEdit.Set;

    /// <summary>The value (the text to find, for Replace).</summary>
    [ObservableProperty]
    private string _value = string.Empty;

    /// <summary>The replacement, for Replace.</summary>
    [ObservableProperty]
    private string _replacement = string.Empty;

    /// <summary>Replace shows a second box.</summary>
    public bool IsReplace => Operation == ParameterEdit.Replace;

    /// <summary>Delete needs no value.</summary>
    public bool IsValueEnabled => Operation != ParameterEdit.Delete;

    /// <summary>The edit as the writer reads it.</summary>
    public ParameterEditRow ToEdit() => new(Parameter ?? string.Empty, Operation, Value, Replacement);

    partial void OnParameterChanged(string? value) => _parameterChanged(this, value);

    partial void OnOperationChanged(string value) => _changed();

    partial void OnValueChanged(string value) => _changed();

    partial void OnReplacementChanged(string value) => _changed();
}
