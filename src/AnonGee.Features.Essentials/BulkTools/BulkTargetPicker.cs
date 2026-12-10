using System.ComponentModel;
using System.Windows.Data;
using AnonGee.Core.Settings;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AnonGee.Features.Essentials.BulkTools;

/// <summary>How often each kind was renamed or deleted; saved between sessions.</summary>
public sealed class BulkToolUsage
{
    /// <summary>Uses by <see cref="BulkTarget"/> name.</summary>
    public Dictionary<string, int> Uses { get; set; } = [];
}

/// <summary>One drop-down entry.</summary>
/// <param name="Info">The kind.</param>
/// <param name="Group">"Most used" or "All types": the drop-down's group header.</param>
public sealed record BulkTargetOption(BulkTargetInfo Info, string Group)
{
    /// <summary>Shown in the drop-down.</summary>
    public string Title => Info.Title;

    /// <inheritdoc />
    public override string ToString() => Title;
}

/// <summary>
/// The element-type drop-down shared by Bulk Rename and Bulk Delete: the three kinds the user
/// works on most come first, then every other kind.
/// </summary>
/// <remarks>
/// The order is fixed when the window opens and only changes on the next open, so the list
/// never jumps while the user is choosing from it.
/// </remarks>
public sealed partial class BulkTargetPicker : ObservableObject
{
    /// <summary>Settings key of <see cref="BulkToolUsage"/>.</summary>
    public const string SettingsKey = "BulkTools";

    /// <summary>How many kinds the "Most used" group holds.</summary>
    public const int FrequentCount = 3;

    private const string FrequentGroup = "Most used";
    private const string OtherGroup = "All types";

    private readonly ISettingsStore _settings;

    /// <summary>Creates the picker over the kinds <paramref name="include"/> accepts (all when null).</summary>
    public BulkTargetPicker(ISettingsStore settings, Func<BulkTargetInfo, bool>? include = null)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        var usage = settings.Load<BulkToolUsage>(SettingsKey);
        Options = Rank(usage.Uses, BulkTargetInfo.All.Where(include ?? (_ => true)).ToList());
        View = new ListCollectionView(Options.ToList());
        View.GroupDescriptions.Add(new PropertyGroupDescription(nameof(BulkTargetOption.Group)));
        _selected = Options[0];
    }

    /// <summary>Every kind, most used first.</summary>
    public IReadOnlyList<BulkTargetOption> Options { get; }

    /// <summary><see cref="Options"/> grouped for the drop-down.</summary>
    public ICollectionView View { get; }

    /// <summary>The kind the window works on.</summary>
    [ObservableProperty]
    private BulkTargetOption _selected;

    /// <summary>Selects <paramref name="target"/> if the picker offers it.</summary>
    public void Select(BulkTarget target) =>
        Selected = Options.FirstOrDefault(o => o.Info.Target == target) ?? Selected;

    /// <summary>Counts one rename or delete of <paramref name="target"/> towards its rank.</summary>
    public void RecordUse(BulkTarget target)
    {
        var usage = _settings.Load<BulkToolUsage>(SettingsKey);
        var key = target.ToString();
        usage.Uses[key] = usage.Uses.GetValueOrDefault(key) + 1;
        _settings.Save(SettingsKey, usage);
    }

    /// <summary>
    /// Orders <paramref name="kinds"/>: the <see cref="FrequentCount"/> most used first (ties and
    /// unused slots filled from <see cref="BulkTargetInfo.DefaultFrequent"/>), then the rest in
    /// their usual order.
    /// </summary>
    public static IReadOnlyList<BulkTargetOption> Rank(IReadOnlyDictionary<string, int> uses, IReadOnlyList<BulkTargetInfo> kinds)
    {
        ArgumentNullException.ThrowIfNull(uses);
        ArgumentNullException.ThrowIfNull(kinds);

        int UsesOf(BulkTargetInfo k) => uses.TryGetValue(k.Target.ToString(), out var n) ? n : 0;
        int DefaultRank(BulkTargetInfo k)
        {
            var i = BulkTargetInfo.DefaultFrequent.ToList().IndexOf(k.Target);
            return i < 0 ? int.MaxValue : i;
        }

        var frequent = kinds
            .Where(k => UsesOf(k) > 0 || DefaultRank(k) != int.MaxValue)
            .OrderByDescending(UsesOf)
            .ThenBy(DefaultRank)
            .Take(FrequentCount)
            .ToList();

        return frequent.Select(k => new BulkTargetOption(k, FrequentGroup))
            .Concat(kinds.Except(frequent).Select(k => new BulkTargetOption(k, OtherGroup)))
            .ToList();
    }
}
