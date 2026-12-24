using AnonGee.Core.Settings;
using AnonGee.Core.Bulk;
using AnonGee.Core.Bulk.Numbering;
using AnonGee.Core.Text;
using AnonGee.Features.Bulk.Shared;
using AnonGee.UI.Bulk;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AnonGee.Features.Bulk.Renumber;

/// <summary>
/// Bulk Renumber: number the ticked sheets, rooms, doors, windows, levels or grids as
/// prefix + counter + suffix, in list, number, name, position or level order. Swaps are safe:
/// the plan detects them and the run goes through temporary numbers.
/// </summary>
public sealed partial class RenumberViewModel : BulkToolViewModel
{
    private static readonly HashSet<string> RuleProperties =
    [
        nameof(Prefix), nameof(Start), nameof(Step), nameof(Digits), nameof(Suffix), nameof(Order),
    ];

    private readonly IRenumberRepository _repository;
    private BulkLoad<NumberedItem>? _load;
    private RenumberPlan? _plan;

    /// <summary>Creates the view model. Call <see cref="BulkToolViewModel.LoadCommand"/> to fill it.</summary>
    public RenumberViewModel(IRenumberRepository repository, BulkKindPicker picker)
        : base("Bulk Renumber", picker) =>
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));

    /// <summary>Text before the counter: "A1".</summary>
    [ObservableProperty]
    private string _prefix = string.Empty;

    /// <summary>First counter value.</summary>
    [ObservableProperty]
    private int _start = 1;

    /// <summary>Counter increment.</summary>
    [ObservableProperty]
    private int _step = 1;

    /// <summary>Minimum digits, zero padded: 3 → 001.</summary>
    [ObservableProperty]
    private int _digits = 2;

    /// <summary>Text after the counter.</summary>
    [ObservableProperty]
    private string _suffix = string.Empty;

    /// <summary>Which ticked item gets the first number.</summary>
    [ObservableProperty]
    private NumberingOrder _order = NumberingOrder.ByCurrent;

    /// <summary>What a number looks like with the current inputs: "A101".</summary>
    public string Sample => Template.Error ?? Template.Format(0);

    private NumberingTemplate Template => new() { Prefix = Prefix, Start = Start, Step = Step, Digits = Digits, Suffix = Suffix };

    /// <inheritdoc />
    protected override IReadOnlySet<string> PreviewProperties => RuleProperties;

    /// <inheritdoc />
    protected override string Verb => "renumber";

    /// <inheritdoc />
    protected override async Task<IReadOnlyList<NamedItem>> LoadItemsAsync(BulkKindInfo kind)
    {
        ArgumentNullException.ThrowIfNull(kind);
        _load = null;
        _load = await _repository.LoadAsync(kind.Key).ConfigureAwait(true);
        return _load.Items.Select(i => new NamedItem(i.Id, i.Name, i.Current)).ToList();
    }

    /// <inheritdoc />
    protected override IReadOnlyList<PreviewRow> BuildPreview(IReadOnlyList<NamedItem> ticked)
    {
        ArgumentNullException.ThrowIfNull(ticked);
        _plan = null;
        OnPropertyChanged(nameof(Sample));
        if (_load is null || ticked.Count == 0)
        {
            return [];
        }

        var ids = ticked.Select(i => i.Id).ToHashSet();
        var selected = RenumberPlan.Sort(_load.Items.Where(i => ids.Contains(i.Id)), Order);
        _plan = RenumberPlan.Create(_load.Items, selected, Template, Info.Scope);
        return _plan.Rows;
    }

    /// <inheritdoc />
    protected override async Task<string> ApplyPlanAsync()
    {
        if (_load is null || _plan is null)
        {
            throw new InvalidOperationException("Nothing to apply.");
        }

        var summary = await _repository.ApplyAsync(_load.Document, Info.Key, _plan.Steps, _plan.NeedsTwoPhase).ConfigureAwait(true);
        return summary.Describe("Renumbered", Info.Noun, "number in use or read-only");
    }

    /// <inheritdoc />
    protected override void WriteChoices(ToolChoices choices)
    {
        ArgumentNullException.ThrowIfNull(choices);
        choices.Set(nameof(Prefix), Prefix);
        choices.Set(nameof(Start), Start);
        choices.Set(nameof(Step), Step);
        choices.Set(nameof(Digits), Digits);
        choices.Set(nameof(Suffix), Suffix);
        choices.Set(nameof(Order), Order);
    }

    /// <inheritdoc />
    protected override void ReadChoices(ToolChoices choices)
    {
        ArgumentNullException.ThrowIfNull(choices);
        Prefix = choices.Text(nameof(Prefix));
        Start = (int)Math.Clamp(choices.Whole(nameof(Start), 1), int.MinValue, int.MaxValue);
        Step = (int)Math.Clamp(choices.Whole(nameof(Step), 1), int.MinValue, int.MaxValue);
        Digits = (int)Math.Clamp(choices.Whole(nameof(Digits), 2), 0, 10);
        Suffix = choices.Text(nameof(Suffix));
        Order = choices.Choice(nameof(Order), NumberingOrder.ByCurrent);
    }
}
