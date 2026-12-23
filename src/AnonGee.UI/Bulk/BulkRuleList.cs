using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using AnonGee.Core.Bulk;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnonGee.UI.Bulk;

/// <summary>One editable rule row: "when Field Operator Value, assign Target".</summary>
public sealed partial class BulkRuleRow : BulkConditionRow
{
    /// <summary>What matching elements get, by name.</summary>
    [ObservableProperty]
    private string _target = string.Empty;

    /// <summary>True when the row has no condition: it matches every element (a catch-all, put it last).</summary>
    public bool IsCatchAll => IsBlank;
}

/// <summary>
/// The ordered rule rows of a rule-based Bulk tool (Workset Assign, View Template Apply), shown
/// by <see cref="BulkRuleListView"/>. The first rule that matches an element wins.
/// </summary>
public sealed partial class BulkRuleList : ObservableObject
{
    /// <summary>Creates the list with one empty row.</summary>
    public BulkRuleList()
    {
        Rows.CollectionChanged += OnRowsChanged;
        Rows.Add(new BulkRuleRow());
    }

    /// <summary>Raised when any row changes, or a row is added or removed.</summary>
    public event EventHandler? Changed;

    /// <summary>The rules, top to bottom.</summary>
    public ObservableCollection<BulkRuleRow> Rows { get; } = [];

    /// <summary>Fields a rule can test, for the field drop-down (it also accepts typed parameter names).</summary>
    [ObservableProperty]
    private IReadOnlyList<string> _fields = [ElementFacts.CategoryField, ElementFacts.LevelField, ElementFacts.NameField];

    /// <summary>What a rule can assign, for the target drop-down.</summary>
    [ObservableProperty]
    private IReadOnlyList<string> _targets = [];

    /// <summary>Every operator, for the operator drop-down.</summary>
    public IReadOnlyList<ConditionOperator> Operators { get; } = Enum.GetValues<ConditionOperator>();

    /// <summary>Every field the rows test that is not built in: the parameters to read from the model.</summary>
    public IReadOnlyCollection<string> ParameterFields(IReadOnlySet<string> builtIn)
    {
        ArgumentNullException.ThrowIfNull(builtIn);
        return BulkConditionRow.ParameterFields(Rows, builtIn);
    }

    /// <summary>
    /// The rows as rules. A row whose target <paramref name="resolve"/> does not know is left
    /// out and named in <paramref name="unknown"/>.
    /// </summary>
    public IReadOnlyList<BulkRule<TTarget>> ToRules<TTarget>(Func<string, TTarget?> resolve, out IReadOnlyList<string> unknown)
        where TTarget : struct
    {
        ArgumentNullException.ThrowIfNull(resolve);
        var rules = new List<BulkRule<TTarget>>();
        var missing = new List<string>();
        foreach (var row in Rows)
        {
            if (string.IsNullOrWhiteSpace(row.Target))
            {
                continue;
            }

            if (resolve(row.Target.Trim()) is { } target)
            {
                rules.Add(new BulkRule<TTarget>(row.Conditions, target, row.Target.Trim()));
            }
            else
            {
                missing.Add(row.Target.Trim());
            }
        }

        unknown = missing;
        return rules;
    }

    /// <summary>The rows as text, one per row ("field, operator, value, target" split by tabs), for remembering.</summary>
    public IReadOnlyList<string> ToLines() =>
        Rows.Where(r => !r.IsBlank || !string.IsNullOrWhiteSpace(r.Target))
            .Select(r => string.Join('\t', Clean(r.Field), r.Operator, Clean(r.Value), Clean(r.Target)))
            .ToList();

    /// <summary>Replaces the rows with <paramref name="lines"/> from <see cref="ToLines"/>; unreadable lines are skipped, and one empty row stays when none is left.</summary>
    public void Load(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        while (Rows.Count > 0)
        {
            Rows.RemoveAt(Rows.Count - 1); // Not Clear(): a reset reports no old rows to unhook.
        }

        foreach (var line in lines)
        {
            var parts = line.Split('\t');
            if (parts.Length == 4 && Enum.TryParse<ConditionOperator>(parts[1], out var op) && Enum.IsDefined(op))
            {
                Rows.Add(new BulkRuleRow { Field = parts[0], Operator = op, Value = parts[2], Target = parts[3] });
            }
        }

        if (Rows.Count == 0)
        {
            Rows.Add(new BulkRuleRow());
        }
    }

    private static string Clean(string text) => (text ?? string.Empty).Replace('\t', ' ').Replace('\n', ' ');

    /// <summary>Adds an empty rule at the end.</summary>
    [RelayCommand]
    private void Add() => Rows.Add(new BulkRuleRow());

    /// <summary>Removes <paramref name="row"/>; the last row is cleared instead, so there is always one.</summary>
    [RelayCommand]
    private void Remove(BulkRuleRow? row)
    {
        if (row is null)
        {
            return;
        }

        if (Rows.Count == 1)
        {
            row.Clear();
            row.Target = string.Empty;
            return;
        }

        Rows.Remove(row);
    }

    private void OnRowsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (BulkRuleRow row in e.OldItems ?? Array.Empty<BulkRuleRow>())
        {
            row.PropertyChanged -= OnRowChanged;
        }

        foreach (BulkRuleRow row in e.NewItems ?? Array.Empty<BulkRuleRow>())
        {
            row.PropertyChanged += OnRowChanged;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e) => Changed?.Invoke(this, EventArgs.Empty);
}
