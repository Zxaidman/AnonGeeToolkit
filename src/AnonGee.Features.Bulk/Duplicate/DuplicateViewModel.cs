using AnonGee.Core.Settings;
using AnonGee.Core.Bulk;
using AnonGee.Core.Bulk.Duplicate;
using AnonGee.Core.Text;
using AnonGee.UI.Bulk;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AnonGee.Features.Bulk.Duplicate;

/// <summary>
/// Bulk Duplicate: copy the ticked views, sheets or view templates 1 to 50 times each, plain,
/// with detailing or as dependents, named by a pattern such as "{name} Copy {n}".
/// </summary>
/// <remarks>
/// Names are planned before anything is created, so the preview shows the exact names and a
/// name already in the model is never reused. Items Revit cannot copy in the chosen mode show
/// as skipped with Revit's reason.
/// </remarks>
public sealed partial class DuplicateViewModel : BulkToolViewModel
{
    /// <summary>Most copies per item; more is almost always a typo, and each copy is a view.</summary>
    public const int MaxCopies = 50;

    private static readonly HashSet<string> RuleProperties = [nameof(Mode), nameof(Copies), nameof(Pattern)];

    private readonly IDuplicateRepository _repository;
    private DuplicateLoad? _load;
    private IReadOnlyList<DuplicateStep> _steps = [];

    /// <summary>Creates the view model. Call <see cref="BulkToolViewModel.LoadCommand"/> to fill it.</summary>
    public DuplicateViewModel(IDuplicateRepository repository, BulkKindPicker picker)
        : base("Bulk Duplicate", picker) =>
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));

    /// <summary>How to copy.</summary>
    [ObservableProperty]
    private DuplicateMode _mode = DuplicateMode.Duplicate;

    /// <summary>Copies per item.</summary>
    [ObservableProperty]
    private int _copies = 1;

    /// <summary>Naming pattern with {name} and {n}.</summary>
    [ObservableProperty]
    private string _pattern = DuplicatePlan.DefaultPattern;

    /// <inheritdoc />
    protected override IReadOnlySet<string> PreviewProperties => RuleProperties;

    /// <inheritdoc />
    protected override bool TickAllOnLoad => false;

    /// <inheritdoc />
    protected override string Verb => "create";

    /// <inheritdoc />
    protected override string ApplyVerb => "Duplicate";

    /// <inheritdoc />
    protected override async Task<IReadOnlyList<NamedItem>> LoadItemsAsync(BulkKindInfo kind)
    {
        ArgumentNullException.ThrowIfNull(kind);
        _load = null;
        _load = await _repository.LoadAsync(kind.Key).ConfigureAwait(true);
        return _load.Items;
    }

    /// <inheritdoc />
    protected override IReadOnlyList<PreviewRow> BuildPreview(IReadOnlyList<NamedItem> ticked)
    {
        ArgumentNullException.ThrowIfNull(ticked);
        _steps = [];
        if (_load is null || ticked.Count == 0)
        {
            return [];
        }

        if (Copies is < 1 or > MaxCopies)
        {
            throw new ArgumentException($"Copies: 1 to {MaxCopies}.");
        }

        if (DuplicatePlan.PatternError(Pattern) is { } error)
        {
            throw new ArgumentException(error);
        }

        var load = _load;
        var allowed = ticked.Where(i => !load.Refusals.ContainsKey((i.Id, Mode))).ToList();
        _steps = DuplicatePlan.Create(load.ExistingNames, allowed, Copies, Pattern);
        var rows = _steps.Select(s => new PreviewRow(s.SourceId, s.SourceName, s.SourceName, s.NewName, ChangeState.Change,
            Copies > 1 ? $"Copy {s.CopyNumber} of {Copies}" : string.Empty)).ToList();
        rows.AddRange(ticked.Where(i => load.Refusals.ContainsKey((i.Id, Mode)))
            .Select(i => new PreviewRow(i.Id, i.Name, i.Name, string.Empty, ChangeState.Skip, load.Refusals[(i.Id, Mode)])));
        return rows;
    }

    /// <inheritdoc />
    protected override async Task<string> ApplyPlanAsync()
    {
        if (_load is null || _steps.Count == 0)
        {
            throw new InvalidOperationException("Nothing to apply.");
        }

        var summary = await _repository.ApplyAsync(_load.Document, Mode, _steps).ConfigureAwait(true);
        var made = $"Created {Plural.Of(summary.Done, "copy", "copies")}";
        return summary.Skipped == 0 ? made : $"{made} ({summary.Skipped} refused by Revit)";
    }

    /// <inheritdoc />
    protected override void WriteChoices(ToolChoices choices)
    {
        ArgumentNullException.ThrowIfNull(choices);
        choices.Set(nameof(Mode), Mode);
        choices.Set(nameof(Copies), Copies);
        choices.Set(nameof(Pattern), Pattern);
    }

    /// <inheritdoc />
    protected override void ReadChoices(ToolChoices choices)
    {
        ArgumentNullException.ThrowIfNull(choices);
        Mode = choices.Choice(nameof(Mode), DuplicateMode.Duplicate);
        Copies = (int)Math.Clamp(choices.Whole(nameof(Copies), 1), 1, MaxCopies);
        Pattern = choices.Text(nameof(Pattern), DuplicatePlan.DefaultPattern);
    }
}
