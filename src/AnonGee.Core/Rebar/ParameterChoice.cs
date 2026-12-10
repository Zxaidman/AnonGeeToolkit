namespace AnonGee.Core.Rebar;

/// <summary>
/// Picks which of several candidate parameter names to read, and parses the comma-separated
/// candidate lists the BBS Generator's settings hold.
/// </summary>
public static class ParameterChoice
{
    /// <summary>How many elements are sampled to choose a parameter.</summary>
    public const int SampleSize = 100;

    /// <summary>
    /// The candidate that has a value on the most sampled elements. A candidate with a value on
    /// every sampled element wins at once; ties go to the earlier candidate; with no hits at all
    /// the first candidate is used.
    /// </summary>
    /// <remarks>
    /// Locking one parameter for the whole run keeps the schedule consistent: without it, one bar
    /// could read "Mark" and its neighbour "Bar Mark". Sampling (not scanning every bar) keeps
    /// large models fast. Ported from <c>_determine_best_param</c>.
    /// </remarks>
    /// <param name="candidates">Parameter names in priority order.</param>
    /// <param name="sampleCount">How many elements were sampled.</param>
    /// <param name="hits">How many sampled elements have a value for a name.</param>
    /// <returns>The chosen name, or null when there are no candidates.</returns>
    public static string? Best(IReadOnlyList<string> candidates, int sampleCount, Func<string, int> hits)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(hits);
        string? best = null;
        var bestCount = -1;
        foreach (var name in candidates)
        {
            var count = hits(name);
            if (count == sampleCount)
            {
                return name;
            }

            if (count > bestCount)
            {
                bestCount = count;
                best = name;
            }
        }

        return best;
    }

    /// <summary>"Mark, Bar Mark ,, Rebar Mark" → ["Mark", "Bar Mark", "Rebar Mark"].</summary>
    public static IReadOnlyList<string> ParseList(string? text) =>
        (text ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>The list as settings text: "Mark, Bar Mark".</summary>
    public static string JoinList(IEnumerable<string> names) => string.Join(", ", names);
}
