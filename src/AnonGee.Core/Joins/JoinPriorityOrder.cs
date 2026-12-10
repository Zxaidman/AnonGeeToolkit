namespace AnonGee.Core.Joins;

/// <summary>Which side of a pair cuts the other.</summary>
public enum CutSide
{
    /// <summary>The first element cuts the second.</summary>
    FirstCuts,

    /// <summary>The second element cuts the first.</summary>
    SecondCuts,
}

/// <summary>
/// The category priority list of Join Priority: the top category cuts everything below it,
/// the bottom one only gets cut.
/// </summary>
public static class JoinPriorityOrder
{
    /// <summary>
    /// The list the window starts with: the saved order, kept only for categories present now,
    /// then every other present category, sorted, at the bottom.
    /// </summary>
    /// <param name="saved">The order remembered from the last run (may be empty).</param>
    /// <param name="present">Categories of the selection and of what it is joined to.</param>
    public static IReadOnlyList<string> Initial(IEnumerable<string>? saved, IEnumerable<string> present)
    {
        ArgumentNullException.ThrowIfNull(present);
        var presentSet = new HashSet<string>(present, StringComparer.Ordinal);
        var ordered = new List<string>();
        foreach (var name in saved ?? [])
        {
            if (presentSet.Contains(name) && !ordered.Contains(name, StringComparer.Ordinal))
            {
                ordered.Add(name);
            }
        }

        // Never-seen categories land at the bottom.
        ordered.AddRange(presentSet.Where(n => !ordered.Contains(n, StringComparer.Ordinal)).Order(StringComparer.Ordinal));
        return ordered;
    }

    /// <summary>
    /// The categories of overlapping elements that are not in <paramref name="current"/> yet, sorted:
    /// the ones the auto-join box appends at the bottom (and removes again when unticked).
    /// </summary>
    public static IReadOnlyList<string> Additions(IEnumerable<string> current, IEnumerable<string> overlapCategories)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(overlapCategories);
        var have = new HashSet<string>(current, StringComparer.Ordinal);
        return overlapCategories.Distinct(StringComparer.Ordinal).Where(n => !have.Contains(n)).Order(StringComparer.Ordinal).ToList();
    }

    /// <summary>Position of each category in <paramref name="order"/> (0 = cuts everything).</summary>
    public static IReadOnlyDictionary<string, int> Ranks(IReadOnlyList<string> order)
    {
        ArgumentNullException.ThrowIfNull(order);
        var rank = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < order.Count; i++)
        {
            rank.TryAdd(order[i], i);
        }

        return rank;
    }

    /// <summary>
    /// Which side cuts: the category higher in the list. Equal ranks (cannot happen for two
    /// different categories) fall to the second, as in the pyRevit tool.
    /// </summary>
    /// <returns>Null when either category is not in the list.</returns>
    public static CutSide? Cutter(IReadOnlyDictionary<string, int> ranks, string firstCategory, string secondCategory)
    {
        ArgumentNullException.ThrowIfNull(ranks);
        if (!ranks.TryGetValue(firstCategory, out var a) || !ranks.TryGetValue(secondCategory, out var b))
        {
            return null;
        }

        return a < b ? CutSide.FirstCuts : CutSide.SecondCuts;
    }
}
