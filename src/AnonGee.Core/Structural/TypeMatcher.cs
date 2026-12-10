namespace AnonGee.Core.Structural;

/// <summary>One loaded type as the matchers see it: a name, an element id and a size in mm.</summary>
/// <param name="Name">The type's name.</param>
/// <param name="Id">The element id value.</param>
/// <param name="SizeMm">Diameter or cover distance in millimetres, or null when the type will not say.</param>
public sealed record SizedType(string Name, long Id, double? SizeMm);

/// <summary>
/// Picks the rebar bar type or cover type a schedule means. Pure: the Revit builders
/// read the loaded types and hand them over.
/// </summary>
/// <remarks>Ported from <c>structural/rebar_types.py</c>.</remarks>
public static class TypeMatcher
{
    /// <summary>How close a cover type's value has to be to count as the one asked for.</summary>
    public const double CoverToleranceMm = 0.5;

    /// <summary>
    /// How close a bar type's diameter has to be. Bar sizes are whole millimetres apart, so
    /// anything looser would start matching 20 mm to a 25 mm type.
    /// </summary>
    public const double DiameterToleranceMm = 0.5;

    /// <summary>Sorts types by size (unknown first), then name, as the Python listing does.</summary>
    public static IReadOnlyList<SizedType> Sort(IEnumerable<SizedType> types) =>
        types.OrderBy(t => t.SizeMm ?? 0.0).ThenBy(t => t.Name, StringComparer.Ordinal).ToList();

    /// <summary>
    /// The best bar type for a scheduled bar, or null. Name first (case-insensitive), because a
    /// project that calls its 16 mm bar "T16" means that one specifically and may well have two
    /// types at the same diameter. Diameter second, so a workbook that names nothing still
    /// resolves. Never a guess when neither matches: the caller shows what is missing instead.
    /// </summary>
    public static SizedType? MatchBar(IReadOnlyList<SizedType> sortedTypes, double? diameterMm, string? nameHint)
    {
        ArgumentNullException.ThrowIfNull(sortedTypes);
        var wanted = (nameHint ?? string.Empty).Trim();
        if (wanted.Length > 0)
        {
            var byName = sortedTypes.FirstOrDefault(t => string.Equals(t.Name.Trim(), wanted, StringComparison.OrdinalIgnoreCase));
            if (byName is not null)
            {
                return byName;
            }
        }

        if (diameterMm is null)
        {
            return null;
        }

        return sortedTypes.FirstOrDefault(t => t.SizeMm is { } d && Math.Abs(d - diameterMm.Value) <= DiameterToleranceMm);
    }

    /// <summary>
    /// The cover type the caller means, or null. Without a hint ("does this project already
    /// cover 50 mm?") the nearest value within tolerance wins, because names vary by template
    /// while 50 mm is 50 mm. With a hint ("is this face's cover type already here?") the name
    /// has to match as well, and null means create it: a footing's top and side cover are both
    /// 50 mm on most schedules, so a value-only match would hand the side face the type named
    /// FOOTING TOP.
    /// </summary>
    public static SizedType? MatchCover(IReadOnlyList<SizedType> types, double? coverMm, double toleranceMm = CoverToleranceMm, string? nameHint = null)
    {
        ArgumentNullException.ThrowIfNull(types);
        if (coverMm is null)
        {
            return null;
        }

        var wanted = (nameHint ?? string.Empty).Trim();
        if (wanted.Length > 0)
        {
            return types.FirstOrDefault(t =>
                string.Equals(t.Name.Trim(), wanted, StringComparison.OrdinalIgnoreCase)
                && t.SizeMm is { } d && Math.Abs(d - coverMm.Value) <= toleranceMm);
        }

        SizedType? best = null;
        double? bestGap = null;
        foreach (var type in types)
        {
            if (type.SizeMm is not { } d)
            {
                continue;
            }

            var gap = Math.Abs(d - coverMm.Value);
            if (gap <= toleranceMm && (bestGap is null || gap < bestGap))
            {
                best = type;
                bestGap = gap;
            }
        }

        return best;
    }

    /// <summary>
    /// The (diameter, name) pairs among <paramref name="wanted"/> that no loaded bar type
    /// supplies, first occurrence order, each pair once.
    /// </summary>
    public static IReadOnlyList<(double? DiameterMm, string Name)> Unresolved(IReadOnlyList<SizedType> sortedTypes, IEnumerable<(double? DiameterMm, string? Name)> wanted)
    {
        ArgumentNullException.ThrowIfNull(wanted);
        var missing = new List<(double?, string)>();
        var seen = new HashSet<(double?, string)>();
        foreach (var (diameter, name) in wanted)
        {
            var key = (diameter, (name ?? string.Empty).Trim());
            if (!seen.Add(key))
            {
                continue;
            }

            if (MatchBar(sortedTypes, diameter, key.Item2) is null)
            {
                missing.Add(key);
            }
        }

        return missing;
    }
}
