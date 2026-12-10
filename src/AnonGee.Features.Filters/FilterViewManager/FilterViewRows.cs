using System.Collections.ObjectModel;
using System.Globalization;
using AnonGee.Core.Filters;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AnonGee.Features.Filters.FilterViewManager;

/// <summary>A category in the Categories column.</summary>
public sealed partial class CategoryItem : ObservableObject
{
    private readonly Action<CategoryItem> _toggled;

    /// <summary>Creates a row that reports a tick to its owner.</summary>
    public CategoryItem(string name, bool isPicked, Action<CategoryItem> toggled)
    {
        Name = name;
        _isPicked = isPicked;
        _toggled = toggled;
    }

    /// <summary>Category name.</summary>
    public string Name { get; }

    /// <summary>Ticked: the rule looks in this category.</summary>
    [ObservableProperty]
    private bool _isPicked;

    partial void OnIsPickedChanged(bool value) => _toggled(this);
}

/// <summary>One saved rule in the list, however many stores hold it.</summary>
public sealed partial class RuleListItem : ObservableObject
{
    private readonly Action _selectionChanged;

    /// <summary>Creates a row for a rule and its identical copies in other stores.</summary>
    public RuleListItem(GroupedRule grouped, Action selectionChanged)
    {
        ArgumentNullException.ThrowIfNull(grouped);
        _selectionChanged = selectionChanged;
        Name = grouped.Rule.Name.Length > 0 ? grouped.Rule.Name : "(unnamed)";
        Badge = string.Join(" + ", grouped.Copies.Select(c => (c.Source.Length > 0 ? c.Source : RuleSource.Machine).ToUpperInvariant())
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
        Summary = grouped.Rule.Summary();
        RuleId = grouped.Rule.Id;
        RuleIds = grouped.Copies.Select(c => c.Id).ToList();
    }

    /// <summary>Rule name.</summary>
    public string Name { get; }

    /// <summary>"MACHINE + SHARED": where it is saved.</summary>
    public string Badge { get; }

    /// <summary>The rule read back as a sentence.</summary>
    public string Summary { get; }

    /// <summary>The id the editor loads.</summary>
    public string RuleId { get; }

    /// <summary>Every copy's id.</summary>
    public IReadOnlyList<string> RuleIds { get; }

    /// <summary>Selected in the list.</summary>
    [ObservableProperty]
    private bool _isSelected;

    partial void OnIsSelectedChanged(bool value) => _selectionChanged();
}

/// <summary>One "parameter / compare / value / unit" row of the rule.</summary>
public sealed partial class ConditionEditorRow : ObservableObject
{
    /// <summary>Marks a parameter Revit will not put in a view filter.</summary>
    public const string NotFilterable = "   (no view filter)";

    /// <summary>The unit choice that means none.</summary>
    public const string NoUnit = "(no unit)";

    private readonly Action _changed;

    /// <summary>Creates a row, filled from <paramref name="condition"/> when given.</summary>
    public ConditionEditorRow(FilterCondition? condition, Action changed)
    {
        _changed = changed;
        if (condition is null)
        {
            return;
        }

        PendingParameter = condition.Parameter;
        _operator = FilterValues.OperatorLabel(condition.Operator) is { Length: > 0 } label ? label : Operators[0];
        _unit = condition.Unit.Length > 0 ? condition.Unit : NoUnit;
        if (FilterValues.IsValueless(condition.Operator))
        {
            return;
        }

        if (condition.Value is IReadOnlyList<object?> pair)
        {
            _value = pair.Count > 0 ? Text(pair[0]) : string.Empty;
            _value2 = pair.Count > 1 ? Text(pair[1]) : string.Empty;
        }
        else
        {
            _value = Text(condition.Value);
        }
    }

    /// <summary>Every compare, in words.</summary>
    public static IReadOnlyList<string> Operators { get; } = FilterValues.Operators.Select(FilterValues.OperatorLabel).ToList();

    /// <summary>"(no unit)" and every unit a value can be typed in.</summary>
    public static IReadOnlyList<string> Units { get; } = [NoUnit, .. FilterValues.KnownUnits];

    /// <summary>The parameter to select once the list arrives (a loaded rule's parameter).</summary>
    public string? PendingParameter { get; set; }

    /// <summary>The parameter as listed (may carry <see cref="NotFilterable"/>).</summary>
    [ObservableProperty]
    private string? _parameter;

    /// <summary>The compare, in words.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBetween), nameof(HasValue))]
    private string _operator = Operators[0];

    /// <summary>The value (the low end, for "is between").</summary>
    [ObservableProperty]
    private string _value = string.Empty;

    /// <summary>The high end, for "is between".</summary>
    [ObservableProperty]
    private string _value2 = string.Empty;

    /// <summary>The unit the value is typed in.</summary>
    [ObservableProperty]
    private string _unit = NoUnit;

    /// <summary>"is between" takes a second value.</summary>
    public bool IsBetween => OperatorKey == "between";

    /// <summary>"is empty" and "is not empty" take none.</summary>
    public bool HasValue => !FilterValues.IsValueless(OperatorKey);

    /// <summary>The plain parameter name.</summary>
    public string ParameterName => Parameter is null
        ? PendingParameter ?? string.Empty
        : Parameter.Replace(NotFilterable, string.Empty, StringComparison.Ordinal).Trim();

    private string OperatorKey => FilterValues.OperatorFromLabel(Operator) ?? "equals";

    /// <summary>Selects the listed choice for <paramref name="choices"/>, keeping the current or pending parameter.</summary>
    public void Offer(IReadOnlyList<string> choices)
    {
        ArgumentNullException.ThrowIfNull(choices);
        var wanted = ParameterName;
        var match = choices.FirstOrDefault(c => FilterNames.Same(c.Replace(NotFilterable, string.Empty, StringComparison.Ordinal).Trim(), wanted));
        if (match is not null)
        {
            Parameter = match;
            PendingParameter = null;
        }
        else if (wanted.Length == 0 && choices.Count > 0)
        {
            Parameter = choices[0];
        }
    }

    /// <summary>The condition as saved.</summary>
    public FilterCondition Read(bool filterable)
    {
        object? value = OperatorKey switch
        {
            "between" => new object?[] { Value, Value2 },
            _ when !HasValue => null,
            _ => Value,
        };
        return new FilterCondition(ParameterName, OperatorKey, value, Unit == NoUnit ? string.Empty : Unit, filterable);
    }

    partial void OnParameterChanged(string? value) => _changed();

    partial void OnOperatorChanged(string value) => _changed();

    partial void OnValueChanged(string value) => _changed();

    partial void OnValue2Changed(string value) => _changed();

    partial void OnUnitChanged(string value) => _changed();

    private static string Text(object? value) => value switch
    {
        null => string.Empty,
        double d => d.ToString("R", CultureInfo.InvariantCulture),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty,
    };
}

/// <summary>What the window asks the user in its own dialogs.</summary>
public interface IFilterViewPrompts
{
    /// <summary>The views ticked in the view picker, or null when cancelled.</summary>
    IReadOnlyList<long>? PickViews(IReadOnlyList<ViewEntry> views, string heading);

    /// <summary>The filter name confirmed, "" when cleared, or null when cancelled.</summary>
    string? ConfirmFilterName(string message, string name, string detail);

    /// <summary>The shared rules file chosen, or null.</summary>
    string? ChooseSharedFile(string? current);

    /// <summary>Opens a folder in Explorer.</summary>
    void OpenFolder(string path);
}

/// <summary>Helper for list refills.</summary>
internal static class Collections
{
    public static void Fill<T>(this ObservableCollection<T> target, IEnumerable<T> items)
    {
        target.Clear();
        foreach (var item in items)
        {
            target.Add(item);
        }
    }
}
