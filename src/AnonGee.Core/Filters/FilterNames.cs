namespace AnonGee.Core.Filters;

/// <summary>
/// Revit's idea of "the same name": case-insensitive, outer whitespace stripped, inner
/// whitespace collapsed.
/// </summary>
/// <remarks>
/// Ported from <c>lib/anongee_filterrules/names.py</c>. A project that already carries
/// <c>BASIC WALL</c> holds the name as far as Revit is concerned, so a duplicate-type check
/// written with plain equality is stricter than Revit and fails inside Revit with "The name
/// is already in use". A saved rule stores names as text (ids do not survive a session, let
/// alone another project), and finding that name again in whatever model is open is this
/// comparison; getting it wrong means a rule that quietly matches nothing.
/// </remarks>
public static class FilterNames
{
    /// <summary>The comparable form of a Revit name. <c>null</c> gives "".</summary>
    public static string Key(string? name)
    {
        if (name is null)
        {
            return string.Empty;
        }

        var parts = name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', parts).ToLowerInvariant();
    }

    /// <summary>
    /// Whether Revit would call these two the same name. <c>null</c> matches nothing,
    /// including another <c>null</c>: a rule with a missing type must not match every type.
    /// </summary>
    public static bool Same(string? left, string? right) =>
        left is not null && right is not null && Key(left) == Key(right);

    /// <summary>The payload of the first row whose name matches <paramref name="name"/>, or default.</summary>
    public static T? Find<T>(IEnumerable<(string Name, T Payload)> rows, string? name)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var wanted = Key(name);
        if (wanted.Length == 0)
        {
            return default;
        }

        foreach (var (rowName, payload) in rows)
        {
            if (Key(rowName) == wanted)
            {
                return payload;
            }
        }

        return default;
    }

    /// <summary>
    /// Deduplicates names by Revit's rule, sorted by key. Blank names are dropped.
    /// </summary>
    public static IReadOnlyList<string> Dedupe(IEnumerable<string?> names) =>
        Dedupe(names.Select(n => (n, 0))).Select(r => r.Name).ToList();

    /// <summary>
    /// Deduplicates <c>(name, payload)</c> rows by Revit's name rule, sorted by key.
    /// The first row wins, so the order sources are passed in is meaningful.
    /// </summary>
    /// <remarks>
    /// A parameter list is built from three sources: what Revit says is filterable, what the
    /// placed elements carry, and what the types carry. The first is the only one whose
    /// "filterable" flag has actually been asked of Revit, so it is passed first on purpose.
    /// Merging those sources is where a bug lived: a model with types loaded and nothing
    /// placed offered no parameters at all.
    /// </remarks>
    public static IReadOnlyList<(string Name, T Payload)> Dedupe<T>(IEnumerable<(string? Name, T Payload)> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var found = new List<(string Name, T Payload, string Key)>();
        foreach (var (name, payload) in rows)
        {
            var key = Key(name);
            if (key.Length == 0 || !seen.Add(key))
            {
                continue;
            }

            found.Add((name!, payload, key));
        }

        return found.OrderBy(r => r.Key, StringComparer.Ordinal).Select(r => (r.Name, r.Payload)).ToList();
    }
}
