using System.ComponentModel;
using System.Windows.Data;
using AnonGee.Core.Bulk;
using AnonGee.Core.Settings;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AnonGee.UI.Bulk;

/// <summary>One drop-down entry.</summary>
/// <param name="Info">The kind.</param>
/// <param name="Group">"Most used" or "All types": the drop-down's group header.</param>
public sealed record BulkKindOption(BulkKindInfo Info, string Group)
{
    /// <summary>Shown in the drop-down.</summary>
    public string Title => Info.Title;

    /// <inheritdoc />
    public override string ToString() => Title;
}

/// <summary>
/// The element-type drop-down of every Bulk tool: the kinds this user works on most in this
/// tool come first, then every other kind. View: <see cref="BulkKindSelector"/>.
/// </summary>
/// <remarks>
/// The order is fixed when the window opens and only changes on the next open, so the list
/// never jumps while the user is choosing from it. Usage is saved per tool under its own
/// settings key, because the kinds someone purges are not the kinds they rename.
/// </remarks>
public sealed partial class BulkKindPicker : ObservableObject
{
    /// <summary>Group header of the most used kinds.</summary>
    public const string FrequentGroup = "Most used";

    /// <summary>Group header of the rest.</summary>
    public const string OtherGroup = "All types";

    private readonly ISettingsStore _settings;
    private readonly string _settingsKey;

    /// <summary>Creates the picker.</summary>
    /// <param name="settings">Where usage is saved.</param>
    /// <param name="settingsKey">This tool's usage key, e.g. "Bulk.Renumber".</param>
    /// <param name="kinds">The kinds the tool offers, in usual order; at least one.</param>
    /// <param name="defaults">Kinds shown first before the user has history.</param>
    public BulkKindPicker(ISettingsStore settings, string settingsKey, IReadOnlyList<BulkKindInfo> kinds, IReadOnlyList<string> defaults)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        ArgumentException.ThrowIfNullOrWhiteSpace(settingsKey);
        ArgumentNullException.ThrowIfNull(kinds);
        ArgumentNullException.ThrowIfNull(defaults);
        if (kinds.Count == 0)
        {
            throw new ArgumentException("A Bulk tool needs at least one element kind.", nameof(kinds));
        }

        _settingsKey = settingsKey;
        var usage = settings.Load<BulkUsage>(settingsKey);
        Options = MostUsedRanking.Rank(usage.Uses, kinds, defaults)
            .Select(r => new BulkKindOption(r.Info, r.IsFrequent ? FrequentGroup : OtherGroup))
            .ToList();
        View = new ListCollectionView(Options.ToList());
        View.GroupDescriptions.Add(new PropertyGroupDescription(nameof(BulkKindOption.Group)));
        _selected = Options.FirstOrDefault(o => string.Equals(o.Info.Key, usage.Last, StringComparison.Ordinal)) ?? Options[0];
    }

    /// <summary>Every kind, most used first.</summary>
    public IReadOnlyList<BulkKindOption> Options { get; }

    /// <summary><see cref="Options"/> grouped for the drop-down.</summary>
    public ICollectionView View { get; }

    /// <summary>The kind the window works on.</summary>
    [ObservableProperty]
    private BulkKindOption _selected;

    /// <summary>The selected kind.</summary>
    public BulkKindInfo Info => Selected.Info;

    /// <summary>False when the tool offers one kind only: the drop-down is then hidden.</summary>
    public bool HasChoice => Options.Count > 1;

    /// <summary>Selects <paramref name="key"/> if the picker offers it.</summary>
    public void Select(string key) =>
        Selected = Options.FirstOrDefault(o => string.Equals(o.Info.Key, key, StringComparison.Ordinal)) ?? Selected;

    /// <summary>Counts one use of <paramref name="key"/> towards its rank (takes effect next time the window opens).</summary>
    public void RecordUse(string key)
    {
        var usage = _settings.Load<BulkUsage>(_settingsKey);
        usage.Record(key);
        _settings.Save(_settingsKey, usage);
    }

    /// <summary>The tool's remembered choices (empty the first time, or after Reset).</summary>
    public ToolChoices LoadChoices() => _settings.Load<ToolChoices>(ChoicesKey);

    /// <summary>Remembers <paramref name="choices"/> and the kind the window is on, for the next open.</summary>
    public void SaveChoices(ToolChoices choices)
    {
        ArgumentNullException.ThrowIfNull(choices);
        _settings.Save(ChoicesKey, choices);
        var usage = _settings.Load<BulkUsage>(_settingsKey);
        usage.Last = Info.Key;
        _settings.Save(_settingsKey, usage);
    }

    private string ChoicesKey => _settingsKey + ".Choices";

    partial void OnSelectedChanged(BulkKindOption value) => OnPropertyChanged(nameof(Info));
}
