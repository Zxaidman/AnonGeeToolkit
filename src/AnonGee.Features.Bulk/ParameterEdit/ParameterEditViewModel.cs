using AnonGee.Core.Bulk;
using AnonGee.Core.Bulk.Parameters;
using AnonGee.Core.Text;
using AnonGee.Revit.Documents;
using AnonGee.UI.Bulk;
using AnonGee.UI.Status;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AnonGee.Features.Bulk.ParameterEdit;

/// <summary>
/// Bulk Parameter Edit: pick an element type and a parameter, choose an operation (set, prefix,
/// suffix, find and replace, clear, copy from another parameter, calculate), check the preview,
/// apply in one transaction.
/// </summary>
/// <remarks>
/// Values are read once per parameter choice for every listed element, so ticking and typing
/// rebuild the preview without calling Revit. Absorbs the "set one value on many" part of
/// Parameter Combine.
/// </remarks>
public sealed partial class ParameterEditViewModel : BulkToolViewModel
{
    private static readonly HashSet<string> RuleProperties =
    [
        nameof(Operation), nameof(Value), nameof(Replacement), nameof(Factor), nameof(Offset), nameof(Decimals),
    ];

    private readonly IParameterEditRepository _repository;
    private readonly Dictionary<long, ParameterTarget> _targets = [];
    private DocumentKey? _document;
    private ParameterEditPlan? _plan;

    /// <summary>Creates the view model. Call <see cref="BulkToolViewModel.LoadCommand"/> to fill it.</summary>
    public ParameterEditViewModel(IParameterEditRepository repository, BulkKindPicker picker)
        : base("Bulk Parameter Edit", picker) =>
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));

    /// <summary>Parameters the listed elements share.</summary>
    [ObservableProperty]
    private IReadOnlyList<string> _parameters = [];

    /// <summary>The parameter to edit.</summary>
    [ObservableProperty]
    private string _parameter = string.Empty;

    /// <summary>What to do to it.</summary>
    [ObservableProperty]
    private ParameterOperation _operation = ParameterOperation.Set;

    /// <summary>Set: the value. Prefix/Suffix: the text. Find and replace: the text to find.</summary>
    [ObservableProperty]
    private string _value = string.Empty;

    /// <summary>Find and replace: the replacement.</summary>
    [ObservableProperty]
    private string _replacement = string.Empty;

    /// <summary>Copy from: the source parameter.</summary>
    [ObservableProperty]
    private string _sourceParameter = string.Empty;

    /// <summary>Calculate: multiplier.</summary>
    [ObservableProperty]
    private double _factor = 1;

    /// <summary>Calculate: offset in the value's own units.</summary>
    [ObservableProperty]
    private double _offset;

    /// <summary>Calculate: decimals kept.</summary>
    [ObservableProperty]
    private int _decimals = 2;

    /// <summary>The rule as the inputs stand.</summary>
    public ParameterEditRule Rule => new()
    {
        Operation = Operation,
        Value = Value,
        Replacement = Replacement,
        SourceParameter = SourceParameter,
        Factor = Factor,
        Offset = Offset,
        Decimals = Decimals,
    };

    /// <inheritdoc />
    protected override IReadOnlySet<string> PreviewProperties => RuleProperties;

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

        _plan = ParameterEditPlan.Create(ticked.Where(i => _targets.ContainsKey(i.Id)).Select(i => _targets[i.Id]), Rule);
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

    partial void OnParameterChanged(string value) => _ = RunAsync(async () =>
    {
        await ReadTargetsAsync().ConfigureAwait(true);
        return StatusMessage.Info(string.IsNullOrEmpty(value) ? "Pick a parameter" : $"Editing {value}");
    });

    partial void OnSourceParameterChanged(string value)
    {
        if (Operation == ParameterOperation.CopyFrom)
        {
            OnParameterChanged(Parameter);
        }
    }

    partial void OnOperationChanged(ParameterOperation value)
    {
        if (value == ParameterOperation.CopyFrom && !string.IsNullOrEmpty(SourceParameter))
        {
            OnParameterChanged(Parameter);
        }
    }

    private async Task ReadTargetsAsync()
    {
        _targets.Clear();
        if (_document is not null && !string.IsNullOrWhiteSpace(Parameter) && Items.Count > 0)
        {
            var source = Operation == ParameterOperation.CopyFrom ? SourceParameter : null;
            var targets = await _repository.ReadAsync(_document, Items.Select(i => i.Id).ToList(), Parameter, source).ConfigureAwait(true);
            foreach (var target in targets)
            {
                _targets[target.Id] = target;
            }
        }

        RefreshPreview();
    }
}
