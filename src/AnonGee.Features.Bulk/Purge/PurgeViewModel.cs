using AnonGee.Core.Settings;
using AnonGee.Core.Bulk;
using AnonGee.Core.Bulk.Purge;
using AnonGee.Core.Text;
using AnonGee.Features.Bulk.Shared;
using AnonGee.UI.Bulk;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AnonGee.Features.Bulk.Purge;

/// <summary>
/// Bulk Purge and Cleanup: list the unused families, types, materials, filters, templates,
/// patterns and styles (or the views on no sheet), tick what to remove, purge in one Undo.
/// </summary>
/// <remarks>
/// Unlike Revit's Purge Unused, it works one kind at a time, shows why each item is listed,
/// can find nested unused items in one scan (Deep scan), and starts with nothing ticked.
/// </remarks>
public sealed partial class PurgeViewModel : BulkToolViewModel
{
    private readonly IPurgeRepository _repository;
    private BulkLoad<PurgeCandidate>? _load;
    private List<PurgeCandidate> _ticked = [];

    /// <summary>Creates the view model. Call <see cref="BulkToolViewModel.LoadCommand"/> to fill it.</summary>
    public PurgeViewModel(IPurgeRepository repository, BulkKindPicker picker)
        : base("Bulk Purge", picker) =>
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));

    /// <summary>Also list what becomes unused once the listed items are gone. Slower.</summary>
    [ObservableProperty]
    private bool _deepScan;

    /// <inheritdoc />
    protected override bool TickAllOnLoad => false;

    /// <inheritdoc />
    protected override string Verb => "purge";

    /// <inheritdoc />
    protected override async Task<IReadOnlyList<NamedItem>> LoadItemsAsync(BulkKindInfo kind)
    {
        ArgumentNullException.ThrowIfNull(kind);
        _load = null;
        _load = await _repository.LoadAsync(kind.Key, DeepScan).ConfigureAwait(true);
        return _load.Items.Select(c => new NamedItem(c.Id, c.Name, c.Pass > 1 ? $"{c.Detail} · nested" : c.Detail)).ToList();
    }

    /// <inheritdoc />
    protected override IReadOnlyList<PreviewRow> BuildPreview(IReadOnlyList<NamedItem> ticked)
    {
        ArgumentNullException.ThrowIfNull(ticked);
        if (_load is null)
        {
            _ticked = [];
            return [];
        }

        var ids = ticked.Select(i => i.Id).ToHashSet();
        _ticked = _load.Items.Where(c => ids.Contains(c.Id)).ToList();
        return PurgePlan.Preview(_ticked);
    }

    /// <inheritdoc />
    protected override async Task<string> ApplyPlanAsync()
    {
        if (_load is null || _ticked.Count == 0)
        {
            throw new InvalidOperationException("Nothing to apply.");
        }

        var summary = await _repository.ApplyAsync(_load.Document, Info.Key, _ticked).ConfigureAwait(true);
        return summary.Describe("Purged", Info.Noun, "in use now or refused by Revit");
    }

    partial void OnDeepScanChanged(bool value) => LoadCommand.Execute(null);

    /// <inheritdoc />
    protected override void WriteChoices(ToolChoices choices)
    {
        ArgumentNullException.ThrowIfNull(choices);
        choices.Set(nameof(DeepScan), DeepScan);
    }

    /// <inheritdoc />
    protected override void ReadChoices(ToolChoices choices)
    {
        ArgumentNullException.ThrowIfNull(choices);
        DeepScan = choices.Flag(nameof(DeepScan), fallback: false);
    }
}
