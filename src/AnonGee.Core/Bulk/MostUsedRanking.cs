namespace AnonGee.Core.Bulk;

/// <summary>How often each kind was used by one Bulk tool; saved between sessions.</summary>
public sealed class BulkUsage
{
    /// <summary>Uses by <see cref="BulkKindInfo.Key"/>.</summary>
    public Dictionary<string, int> Uses { get; set; } = [];

    /// <summary>The kind the window was left on, opened first next time; null before the first close.</summary>
    public string? Last { get; set; }

    /// <summary>Counts one use of <paramref name="key"/>.</summary>
    public void Record(string key)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        Uses[key] = Uses.GetValueOrDefault(key) + 1;
    }
}

/// <summary>One kind in ranked order.</summary>
/// <param name="Info">The kind.</param>
/// <param name="IsFrequent">True for the "Most used" group at the top.</param>
public sealed record RankedKind(BulkKindInfo Info, bool IsFrequent);

/// <summary>Orders a drop-down of kinds so the ones a user works on most come first.</summary>
public static class MostUsedRanking
{
    /// <summary>How many kinds the "Most used" group holds.</summary>
    public const int DefaultFrequentCount = 3;

    /// <summary>
    /// Orders <paramref name="kinds"/>: up to <paramref name="count"/> most used first (ties and
    /// unused slots filled from <paramref name="defaults"/>, in their order), then the rest in
    /// their usual order.
    /// </summary>
    /// <param name="uses">Uses by key; unknown keys are ignored.</param>
    /// <param name="kinds">Every kind the tool offers, in usual order.</param>
    /// <param name="defaults">Keys shown first before the user has any history.</param>
    /// <param name="count">Size of the "Most used" group.</param>
    public static IReadOnlyList<RankedKind> Rank(
        IReadOnlyDictionary<string, int> uses,
        IReadOnlyList<BulkKindInfo> kinds,
        IReadOnlyList<string> defaults,
        int count = DefaultFrequentCount)
    {
        ArgumentNullException.ThrowIfNull(uses);
        ArgumentNullException.ThrowIfNull(kinds);
        ArgumentNullException.ThrowIfNull(defaults);
        ArgumentOutOfRangeException.ThrowIfNegative(count);

        int UsesOf(BulkKindInfo k) => uses.TryGetValue(k.Key, out var n) ? Math.Max(n, 0) : 0;
        int DefaultRank(BulkKindInfo k)
        {
            for (var i = 0; i < defaults.Count; i++)
            {
                if (string.Equals(defaults[i], k.Key, StringComparison.Ordinal))
                {
                    return i;
                }
            }

            return int.MaxValue;
        }

        // OrderBy is stable, so kinds with equal uses and no default keep their usual order.
        var frequent = kinds
            .Where(k => UsesOf(k) > 0 || DefaultRank(k) != int.MaxValue)
            .OrderByDescending(UsesOf)
            .ThenBy(DefaultRank)
            .Take(count)
            .ToList();

        return frequent.Select(k => new RankedKind(k, true))
            .Concat(kinds.Except(frequent).Select(k => new RankedKind(k, false)))
            .ToList();
    }
}
