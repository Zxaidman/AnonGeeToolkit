using AnonGee.Core.Settings;
using AnonGee.Core.Bulk;
using AnonGee.Core.Bulk.Filters;
using AnonGee.Core.Text;
using AnonGee.Revit.Views;
using AnonGee.UI.Bulk;
using AnonGee.UI.Lists;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AnonGee.Features.Bulk.ViewFilters;

/// <summary>
/// Bulk View Filters: add or remove a set of view filters on many views or view templates at once,
/// with a preview of each one's filters before and after, in one Undo.
/// </summary>
/// <remarks>
/// The drop-down picks Views or View Templates; the middle column ticks the filters. A view whose
/// template controls filters is skipped unless the user picks a fix. Rules: <see cref="FilterSetPlan"/>.
/// </remarks>
public sealed partial class ViewFiltersViewModel : BulkToolViewModel
{
    private static readonly HashSet<string> RuleProperties = [nameof(Action), nameof(TemplateFix)];

    private readonly IViewFiltersRepository _repository;
    private ViewFiltersLoad? _load;
    private List<FilterSetStep> _steps = [];

    /// <summary>Creates the view model. Call <see cref="BulkToolViewModel.LoadCommand"/> to fill it.</summary>
    public ViewFiltersViewModel(IViewFiltersRepository repository, BulkKindPicker picker)
        : base("Bulk View Filters", picker)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        Filters.CheckedChanged += (_, _) => RefreshPreview();
    }

    /// <summary>The filters to add or remove.</summary>
    public CheckList<long> Filters { get; } = new();

    /// <summary>Add or remove.</summary>
    [ObservableProperty]
    private FilterSetAction _action = FilterSetAction.Add;

    /// <summary>What to do with a view whose template controls filters. Skip by default: both fixes reach beyond the view's own filters.</summary>
    [ObservableProperty]
    private ViewTemplateFix _templateFix = ViewTemplateFix.None;

    /// <summary>True when a ticked view's template controls its filters, so the fix choice matters.</summary>
    [ObservableProperty]
    private bool _hasControlledViews;

    /// <inheritdoc />
    protected override IReadOnlySet<string> PreviewProperties => RuleProperties;

    /// <inheritdoc />
    protected override bool TickAllOnLoad => false;

    /// <inheritdoc />
    protected override string ApplyVerb => "Update";

    /// <inheritdoc />
    protected override async Task<IReadOnlyList<NamedItem>> LoadItemsAsync(BulkKindInfo kind)
    {
        ArgumentNullException.ThrowIfNull(kind);
        _load = null;
        var load = await _repository.LoadAsync(kind.Key).ConfigureAwait(true);
        var ticked = Filters.CheckedValues.ToHashSet();
        Filters.Reset(load.Filters.Select(f => new SelectableItem<long>(f.Id, f.Name, f.Detail, ticked.Contains(f.Id))), keepOrder: true);
        _load = load;
        return load.Items;
    }

    /// <inheritdoc />
    protected override IReadOnlyList<PreviewRow> BuildPreview(IReadOnlyList<NamedItem> ticked)
    {
        ArgumentNullException.ThrowIfNull(ticked);
        _steps = [];
        var load = _load;
        if (load is null || ticked.Count == 0)
        {
            HasControlledViews = false;
            return [];
        }

        HasControlledViews = ticked.Any(i => load.Holders[i.Id].ControllingTemplate is not null);
        var chosen = Filters.CheckedValues;
        if (chosen.Count == 0)
        {
            throw new ArgumentException(Action == FilterSetAction.Add ? "Tick the filters to add." : "Tick the filters to remove.");
        }

        var names = load.Filters.ToDictionary(f => f.Id, f => f.Name);
        string Text(IEnumerable<long> ids) => string.Join(", ", ids.Select(id => names.GetValueOrDefault(id, $"#{id}")));

        var fix = TemplateFix != ViewTemplateFix.None;
        var steps = ticked.Select(i => FilterSetPlan.For(load.Holders[i.Id], chosen, Action, fix)).ToList();
        _steps = steps.Where(s => s.State == ChangeState.Change).ToList();
        return ticked.Zip(steps, (item, step) =>
            new PreviewRow(item.Id, item.Name, Text(load.Holders[item.Id].Filters), Text(step.After), step.State, step.Note)).ToList();
    }

    /// <inheritdoc />
    protected override async Task<string> ApplyPlanAsync()
    {
        if (_load is null || _steps.Count == 0)
        {
            throw new InvalidOperationException("Nothing to change.");
        }

        var summary = await _repository.ApplyAsync(_load.Document, _steps, TemplateFix).ConfigureAwait(true);
        return summary.Describe(Action == FilterSetAction.Add ? "Added filters to" : "Removed filters from", Info.Noun, "Revit refused, see the log");
    }

    /// <inheritdoc />
    protected override void WriteChoices(ToolChoices choices)
    {
        ArgumentNullException.ThrowIfNull(choices);
        choices.Set(nameof(Action), Action);
        choices.Set(nameof(TemplateFix), TemplateFix);
    }

    /// <inheritdoc />
    protected override void ReadChoices(ToolChoices choices)
    {
        ArgumentNullException.ThrowIfNull(choices);
        Action = choices.Choice(nameof(Action), FilterSetAction.Add);
        TemplateFix = choices.Choice(nameof(TemplateFix), ViewTemplateFix.None);
    }
}
