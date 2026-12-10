namespace AnonGee.Core.Structural;

/// <summary>The result of matching a whole schedule's names to the model's.</summary>
/// <param name="Resolved">Schedule name to model name.</param>
/// <param name="Notes">How each non-exact match was reached.</param>
/// <param name="Missing">Every name that could not be matched, and why.</param>
public sealed record NameMap(IReadOnlyDictionary<string, string> Resolved, IReadOnlyList<string> Notes, IReadOnlyList<string> Missing);

/// <summary>
/// Matches the names in a schedule to the names in a model: a schedule says Foundation, the
/// model says <c>00 Ground Lvl.</c>. Ported from <c>rc_automation/naming.py</c>.
/// </summary>
/// <remarks>
/// Four passes, loosening in order (exact; case and spacing; significant words; one contained
/// in the other; storey number), and each must be unambiguous before it is accepted. A guess
/// that quietly puts a foundation on the second floor is far worse than a message naming the
/// three levels it could have meant.
/// </remarks>
public static class NameMatcher
{
    /// <summary>Words that say what a level is rather than which one it is.</summary>
    public static readonly IReadOnlyList<string> LevelNoise = ["level", "lvl", "storey", "story", "floor", "flr", "elevation", "elev", "el", "ffl", "sfl", "tos"];

    /// <summary>
    /// The name with its ordinal and noise words taken off: <c>00 Ground Lvl.</c> and
    /// <c>Ground Level</c> both come out as <c>ground</c>.
    /// </summary>
    public static string Significant(string? text, IReadOnlyList<string>? noise = null)
    {
        noise ??= LevelNoise;
        var words = Words(text);
        return string.Concat(words.Where(w => !noise.Contains(w) && !w.All(char.IsDigit)));
    }

    /// <summary>
    /// Which storey a name is about, or null when it does not say or its numbers disagree.
    /// <c>Level 1</c>, <c>L1</c> and <c>01 1st Floor Lvl.</c> are all storey 1.
    /// </summary>
    public static long? Ordinal(string? text)
    {
        var numbers = new List<long>();
        var digits = new System.Text.StringBuilder();
        foreach (var ch in (text ?? string.Empty) + " ")
        {
            if (char.IsAsciiDigit(ch))
            {
                digits.Append(ch);
            }
            else if (digits.Length > 0)
            {
                numbers.Add(long.Parse(digits.ToString(), System.Globalization.CultureInfo.InvariantCulture));
                digits.Clear();
            }
        }

        if (numbers.Count == 0)
        {
            return null;
        }

        return numbers.All(n => n == numbers[0]) ? numbers[0] : null;
    }

    /// <summary>
    /// Which candidate <paramref name="wanted"/> means. The note is null on an exact match and
    /// otherwise says how the match was reached, or why none was.
    /// </summary>
    public static (string? Match, string? Note) Resolve(IReadOnlyList<string> candidates, string? wanted, IReadOnlyList<string>? noise = null)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        noise ??= LevelNoise;
        if (string.IsNullOrEmpty(wanted))
        {
            return (null, "nothing named");
        }

        if (candidates.Count == 0)
        {
            return (null, "the model has none");
        }

        if (candidates.Contains(wanted))
        {
            return (wanted, null);
        }

        var folded = ScheduleText.Fold(wanted);
        var matches = candidates.Where(n => ScheduleText.Fold(n) == folded).ToList();
        if (matches.Count == 1)
        {
            return (matches[0], $"matched '{matches[0]}' ignoring case and spacing");
        }

        if (matches.Count > 1)
        {
            return (null, Ambiguous(wanted, matches));
        }

        var target = Significant(wanted, noise);
        if (target.Length > 0)
        {
            matches = candidates.Where(n => Significant(n, noise) == target).ToList();
            if (matches.Count == 1)
            {
                return (matches[0], $"matched '{matches[0]}'");
            }

            if (matches.Count > 1)
            {
                return (null, Ambiguous(wanted, matches));
            }

            // One contained in the other. Empty significants are excluded: "" is inside everything.
            matches = candidates.Where(n =>
            {
                var s = Significant(n, noise);
                return s.Length > 0 && (s.Contains(target, StringComparison.Ordinal) || target.Contains(s, StringComparison.Ordinal));
            }).ToList();
            if (matches.Count == 1)
            {
                return (matches[0], $"matched '{matches[0]}' loosely");
            }

            if (matches.Count > 1)
            {
                return (null, Ambiguous(wanted, matches));
            }
        }

        // Storey number: what catches "Level 1" against "01 1st Floor Lvl.".
        var storey = Ordinal(wanted);
        if (storey is not null)
        {
            matches = candidates.Where(n => Ordinal(n) == storey).ToList();
            if (matches.Count == 1)
            {
                return (matches[0], $"matched '{matches[0]}' by storey number");
            }

            if (matches.Count > 1)
            {
                return (null, Ambiguous(wanted, matches));
            }
        }

        return (null, $"nothing in the model resembles '{wanted}'");
    }

    /// <summary>
    /// Matches a whole schedule's worth of names. <paramref name="overrides"/> (an explicit
    /// schedule name to model name, from a LEVELS sheet) wins over every pass; one pointing at
    /// a name the model lacks is stale, so it is reported and the passes run anyway.
    /// </summary>
    public static NameMap BuildMap(
        IReadOnlyList<string> candidates,
        IEnumerable<string?> wantedNames,
        IReadOnlyList<KeyValuePair<string, string>>? overrides = null,
        IReadOnlyList<string>? noise = null)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(wantedNames);
        var resolved = new Dictionary<string, string>(StringComparer.Ordinal);
        var notes = new List<string>();
        var missing = new List<string>();
        foreach (var wanted in wantedNames.Where(n => !string.IsNullOrEmpty(n)).Select(n => n!).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            var mapped = overrides?.FirstOrDefault(p => p.Key == wanted).Value;
            if (!string.IsNullOrEmpty(mapped) && candidates.Contains(mapped))
            {
                resolved[wanted] = mapped;
                notes.Add($"{wanted} → {mapped} (mapped)");
                continue;
            }

            var (matched, note) = Resolve(candidates, wanted, noise);
            if (!string.IsNullOrEmpty(mapped))
            {
                var stale = $"{wanted}: mapped to '{mapped}', which this model does not have";
                if (matched is null)
                {
                    missing.Add($"{stale} — and {note}");
                    continue;
                }

                notes.Add($"{stale}; matched '{matched}' instead");
                resolved[wanted] = matched;
                continue;
            }

            if (matched is null)
            {
                missing.Add($"{wanted}: {note}");
            }
            else
            {
                resolved[wanted] = matched;
                if (note is not null)
                {
                    notes.Add($"{wanted} → {note}");
                }
            }
        }

        return new NameMap(resolved, notes, missing);
    }

    private static string Ambiguous(string wanted, IEnumerable<string> matches) =>
        $"'{wanted}' could be {string.Join(" or ", matches.Order(StringComparer.Ordinal).Select(n => $"'{n}'"))} — rename one, or map it explicitly";

    private static List<string> Words(string? text)
    {
        var cleaned = new System.Text.StringBuilder();
        foreach (var ch in text ?? string.Empty)
        {
            cleaned.Append(char.IsLetterOrDigit(ch) ? ch : ' ');
        }

        return [.. cleaned.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => w.ToLowerInvariant())];
    }
}
