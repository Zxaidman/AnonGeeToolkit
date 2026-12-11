using System.ComponentModel;
using AnonGee.Core.Bulk;
using AnonGee.Core.Bulk.Parameters;
using AnonGee.Core.Text;
using AnonGee.Revit.Documents;
using AnonGee.UI.Bulk;
using AnonGee.UI.Status;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnonGee.Features.Bulk.ParameterEdit;

/// <summary>
/// Bulk Parameter Edit: pick elements and a parameter, optionally narrow them with Where
/// conditions, choose an operation, check the preview, apply in one transaction.
/// </summary>
/// <remarks>
/// <para>Values are read once per parameter choice for every listed element, with the extra
/// parameters that formula tokens and conditions name, so ticking and typing rebuild the preview
/// without calling Revit. A new token or condition field triggers one more read.</para>
/// <para>Replaces One Filter Parameter, Multi Filter Parameter and Parameter Combine (3.1.0):
/// their element scopes are the Selected / Active View / All Model Elements kinds, their filters
/// are the Where conditions, and Combine's formula, sequence and case are operations here.</para>
/// </remarks>
public sealed partial class ParameterEditViewModel : BulkToolViewModel
{
    private static readonly HashSet<string> RuleProperties =
    [
        nameof(Operation), nameof(Value), nameof(Replacement), nameof(Case), nameof(Factor), nameof(Offset), nameof(Decimals), nameof(Step),
    ];

    private readonly IParameterEditRepository _repository;
    private readonly Dictionary<long, ParameterTarget> _targets = [];
    private HashSet<string> _readFields = new(StringComparer.OrdinalIgnoreCase);
    private DocumentKey? _document;
    private ParameterEditPlan? _plan;

    /// <summary>Creates the view model. Call <see cref="BulkToolViewModel.LoadCommand"/> to fill it.</summary>
    public ParameterEditViewModel(IParameterEditRepository repository, BulkKindPicker picker)
        : base("Bulk Parameter Edit", picker)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        Where.Changed += (_, _) =>
        {
            OnPropertyChanged(nameof(WhereSummary));
            OnFieldsChanged(refresh: true);
        };
    }

    /// <summary>Only elements that pass these are edited (and selected).</summary>
    public BulkConditionList Where { get; } = new();

    /// <summary>The Where card's header tag: "2 conditions", or empty when none.</summary>
    public string WhereSummary => Where.Conditions.Count switch
    {
        0 => string.Empty,
        1 => "1 condition",
        var n => $"{n} conditions · {(Where.MatchAll ? "all" : "any")}",
    };

    /// <summary>Every case, for the Case drop-down.</summary>
    public IReadOnlyList<TextCase> Cases { get; } = Enum.GetValues<TextCase>();

    /// <summary>Parameters the listed elements share.</summary>
    [ObservableProperty]
    private IReadOnlyList<string> _parameters = [];

    /// <summary>The parameter to edit.</summary>
    [ObservableProperty]
    private string _parameter = string.Empty;

    /// <summary>What to do to it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ValueLabel), nameof(ShowValue), nameof(ShowReplacement), nameof(ShowCase),
        nameof(ShowCalculate), nameof(ShowDecimals), nameof(ShowStep))]
    private ParameterOperation _operation = ParameterOperation.Set;

    /// <summary>Set: the value. Prefix/Suffix: the text. Find and replace: the text to find. Formula: the formula. Sequence: the first value.</summary>
    [ObservableProperty]
    private string _value = string.Empty;

    /// <summary>Find and replace: the replacement.</summary>
    [ObservableProperty]
    private string _replacement = string.Empty;

    /// <summary>Case: the case to change to.</summary>
    [ObservableProperty]
    private TextCase _case = TextCase.Upper;

    /// <summary>Calculate: multiplier.</summary>
    [ObservableProperty]
    private double _factor = 1;

    /// <summary>Calculate: offset in the value's own units.</summary>
    [ObservableProperty]
    private double _offset;

    /// <summary>Calculate and number formulas: decimals kept.</summary>
    [ObservableProperty]
    private int _decimals = 2;

    /// <summary>Sequence: added for each next element.</summary>
    [ObservableProperty]
    private long _step = 1;

    /// <summary>The label over the main input, named for what the operation does with it.</summary>
    public string ValueLabel => Operation switch
    {
        ParameterOperation.Prefix or ParameterOperation.Suffix => "Text",
        ParameterOperation.FindReplace => "Find",
        ParameterOperation.Formula => "Formula",
        ParameterOperation.Sequence => "Start at",
        _ => "Value",
    };

    /// <summary>True when the operation takes the main input.</summary>
    public bool ShowValue => Operation is not (ParameterOperation.Case or ParameterOperation.Clear or ParameterOperation.Calculate);

    /// <summary>True for Find and replace.</summary>
    public bool ShowReplacement => Operation == ParameterOperation.FindReplace;

    /// <summary>True for Case.</summary>
    public bool ShowCase => Operation == ParameterOperation.Case;

    /// <summary>True for Calculate.</summary>
    public bool ShowCalculate => Operation == ParameterOperation.Calculate;

    /// <summary>True when the result may be a number that needs rounding.</summary>
    public bool ShowDecimals => Operation is ParameterOperation.Calculate or ParameterOperation.Formula;

    /// <summary>True for Sequence.</summary>
    public bool ShowStep => Operation == ParameterOperation.Sequence;

    /// <summary>The rule as the inputs stand.</summary>
    public ParameterEditRule Rule => new()
    {
        Operation = Operation,
        Value = Value,
        Replacement = Replacement,
        Case = Case,
        Factor = Factor,
        Offset = Offset,
        Decimals = Decimals,
        Step = Step,
    };

    /// <inheritdoc />
    protected override IReadOnlySet<string> PreviewProperties => RuleProperties;

    /// <summary>Parameters to read besides the edited one: formula tokens and condition fields.</summary>
    private HashSet<string> NeededFields
    {
        get
        {
            var fields = new HashSet<string>(Rule.Reads, StringComparer.OrdinalIgnoreCase);
            fields.UnionWith(Where.ParameterFields(BuiltInFields));
            fields.ExceptWith(BuiltInFields);
            return fields;
        }
    }

    private static IReadOnlySet<string> BuiltInFields { get; } =
        new HashSet<string>([ElementFacts.NameField, ElementFacts.CategoryField, ElementFacts.LevelField], StringComparer.OrdinalIgnoreCase);

    /// <inheritdoc />
    protected override async Task<IReadOnlyList<NamedItem>> LoadItemsAsync(BulkKindInfo kind)
    {
        var load = await _repository.LoadAsync(kind.Key).ConfigureAwait(true);
        _document = load.Document;
        _targets.Clear();
        return load.Items;
    }

    /// <inheritdoc />
    protected override async Task OnItemsLoadedAsync()
    {
        if (_document is null)
        {
            return;
        }

        Parameters = Items.Count == 0 ? [] : await _repository.ParameterNamesAsync(_document, Items.Select(i => i.Id).ToList()).ConfigureAwait(true);
        Where.Fields = [ElementFacts.CategoryField, ElementFacts.LevelField, ElementFacts.NameField, .. Parameters];
        if (!Parameters.Contains(Parameter, StringComparer.Ordinal))
        {
            Parameter = string.Empty; // Kind changed: the old parameter may not exist here.
        }
        else
        {
            await ReadTargetsAsync().ConfigureAwait(true);
        }
    }

    /// <inheritdoc />
    protected override IReadOnlyList<PreviewRow> BuildPreview(IReadOnlyList<NamedItem> ticked)
    {
        _plan = null;
        if (string.IsNullOrWhiteSpace(Parameter))
        {
            throw new ArgumentException("Pick the parameter to edit.");
        }

        if (_targets.Count == 0)
        {
            return [];
        }

        var conditions = Where.Conditions;
        _plan = ParameterEditPlan.Create(ticked.Where(i => _targets.ContainsKey(i.Id)).Select(i => _targets[i.Id]), Rule, conditions, Where.MatchAll);
        if (_plan.Rows.Count == 0 && conditions.Count > 0 && ticked.Count > 0)
        {
            throw new ArgumentException($"No ticked {Info.Noun} passes the conditions.");
        }

        return _plan.Rows;
    }

    /// <inheritdoc />
    protected override async Task<string> ApplyPlanAsync()
    {
        if (_document is null || _plan is null)
        {
            throw new InvalidOperationException("Nothing to apply.");
        }

        var summary = await _repository.ApplyAsync(_document, Parameter, _plan.Steps).ConfigureAwait(true);
        return summary.Describe($"Set {Parameter} on", Info.Noun, "read-only or refused by Revit");
    }

    private bool CanSelect() => !IsBusy && _document is not null;

    /// <summary>Selects in Revit the ticked elements that pass the conditions.</summary>
    [RelayCommand(CanExecute = nameof(CanSelect))]
    private Task SelectAsync() => RunAsync(async () =>
    {
        // Without a parameter there is no plan; the conditions then need no parameter values
        // beyond what was read, so fall back to the ticked items.
        var ids = _plan?.Matches ?? TickedItems.Select(i => i.Id).ToList();
        var count = await _repository.SelectAsync(_document!, ids).ConfigureAwait(true);
        return StatusMessage.Success($"Selected {Plural.Of(count, Info.Noun, Info.Plural)} in Revit");
    });

    partial void OnParameterChanged(string value) => _ = RunAsync(async () =>
    {
        await ReadTargetsAsync().ConfigureAwait(true);
        return StatusMessage.Info(string.IsNullOrEmpty(value) ? "Pick a parameter" : $"Editing {value}");
    });

    // Value and Operation are rule properties: the base re-previews after these run.
    partial void OnValueChanged(string value) => OnFieldsChanged(refresh: false);

    partial void OnOperationChanged(ParameterOperation value) => OnFieldsChanged(refresh: false);

    /// <inheritdoc />
    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName == nameof(IsBusy))
        {
            SelectCommand.NotifyCanExecuteChanged();
        }
    }

    /// <summary>Reads again when a formula token or condition names a parameter not read yet; else re-previews when asked.</summary>
    private void OnFieldsChanged(bool refresh)
    {
        if (_targets.Count > 0 && !NeededFields.IsSubsetOf(_readFields))
        {
            _ = RunAsync(async () =>
            {
                await ReadTargetsAsync().ConfigureAwait(true);
                return Status;
            });
            return;
        }

        if (refresh)
        {
            RefreshPreview();
        }
    }

    private async Task ReadTargetsAsync()
    {
        _targets.Clear();
        if (_document is not null && !string.IsNullOrWhiteSpace(Parameter) && Items.Count > 0)
        {
            var fields = NeededFields;
            var targets = await _repository.ReadAsync(_document, Items.Select(i => i.Id).ToList(), Parameter, fields).ConfigureAwait(true);
            foreach (var target in targets)
            {
                _targets[target.Id] = target;
            }

            _readFields = fields;
        }

        RefreshPreview();
    }
}
