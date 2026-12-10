using AnonGee.Core.Structural;

namespace AnonGee.Core.Bridge;

/// <summary>
/// The repeating schedule label every placed element carries, and where it goes.
/// </summary>
/// <remarks>
/// <para>Ported from <c>commands/_marks.py</c> (the pure half). Two parameters, two jobs:
/// Revit's <c>Mark</c> is expected to be unique per instance and gets the key
/// (<see cref="PlacementRow.UniqueMark"/>, for example <c>C1-A1-S1</c>); the schedule label
/// repeats on purpose (<c>C1</c> up a whole stack) and goes to the parameter INFO names under
/// <see cref="LabelKey"/>. Getting them the wrong way round is what produced "Elements have
/// duplicate Mark values" on the first real run.</para>
/// </remarks>
public static class ScheduleLabels
{
    /// <summary>The INFO key naming the parameter(s) that carry the repeating label.</summary>
    public const string LabelKey = "SCHEDULE_MARK_PARAM";

    /// <summary>
    /// The parameters that may carry the label, in order, from INFO. A list because they are not
    /// equivalent: a shared parameter is the proper home, ID an existing one that will at least
    /// schedule, Comments where things end up when nothing better exists.
    /// </summary>
    public static IReadOnlyList<string> Candidates(IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyList<string>>>? sheets) =>
        WorkbookSheets.Info(sheets, LabelKey) is { } cell ? Split(cell) : [];

    /// <summary><c>"S_ScheduleMark, ID; Comments"</c> gives the three, in order, without repeats.</summary>
    public static IReadOnlyList<string> Split(string? cell)
    {
        var found = new List<string>();
        foreach (var part in (cell ?? string.Empty).Replace(';', ',').Split(','))
        {
            var name = part.Trim();
            if (name.Length > 0 && !found.Contains(name))
            {
                found.Add(name);
            }
        }

        return found;
    }

    /// <summary>
    /// Folded TypeMark to schedule label, for one placement sheet. <c>{prefix}</c> is the letters
    /// the TypeMark starts with and <c>{n}</c> counts distinct TypeMarks within that prefix, in
    /// the order the sheet lists them (first appearance, never sorted: sorting would renumber
    /// every beam the day somebody adds a section).
    /// </summary>
    public static IReadOnlyDictionary<string, string> Labels(IEnumerable<PlacementRow> rows, IReadOnlyDictionary<string, string>? patterns, string key)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var seen = new Dictionary<string, string>(StringComparer.Ordinal);
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            var folded = ScheduleText.Fold(row.TypeMark);
            if (folded.Length == 0 || seen.ContainsKey(folded))
            {
                continue;
            }

            var prefix = Prefix(row.TypeMark);
            counts[prefix] = counts.GetValueOrDefault(prefix) + 1;
            seen[folded] = NamingPatterns.Render(patterns, key, new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["prefix"] = prefix,
                ["n"] = counts[prefix],
                ["level"] = string.Empty,
                ["grid"] = string.Empty,
            });
        }

        return seen;
    }

    /// <summary>
    /// Labels that cover two sections (a <c>B{n}</c> pattern counts within a prefix but does not
    /// print it, so a plinth beam and a floor beam both come out B1). Reported, not prevented.
    /// </summary>
    public static IReadOnlyList<(string Label, IReadOnlyList<string> TypeMarks)> Collisions(IReadOnlyDictionary<string, string> labels)
    {
        ArgumentNullException.ThrowIfNull(labels);
        return labels.OrderBy(p => p.Key, StringComparer.Ordinal)
            .GroupBy(p => p.Value, StringComparer.Ordinal)
            .Where(g => g.Count() > 1)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => (g.Key, (IReadOnlyList<string>)g.Select(p => p.Key).ToList()))
            .ToList();
    }

    /// <summary>The warning for one collision.</summary>
    public static string CollisionMessage(string label, IReadOnlyList<string> sharing, string patternKey) =>
        $"{sharing.Count} sections would all schedule as '{label}': {string.Join(", ", sharing)}. The {patternKey} pattern counts within a prefix but does not print it - use '{{prefix}}{{n}}' on NAMING so they read PB1 and B1.";

    /// <summary>The letters a TypeMark starts with, upper-cased: <c>PB</c> from <c>PB-230x450</c>.</summary>
    public static string Prefix(string? typeMark)
    {
        var letters = new string((typeMark ?? string.Empty).TakeWhile(char.IsLetter).ToArray());
        return letters.ToUpperInvariant();
    }
}
