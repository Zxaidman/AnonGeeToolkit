using System.Globalization;
using AnonGee.Core.Units;

namespace AnonGee.Core.Slabs;

/// <summary>A slab type as the resolver sees it.</summary>
/// <param name="Id">Element id of the type (0 for the source when it does not matter).</param>
/// <param name="Name">Type name.</param>
/// <param name="LayerSignature">Compound structure fingerprint (widths, materials, functions), or null without one.</param>
/// <param name="WidthFeet">Total thickness, ft.</param>
public sealed record SlabTypeInfo(long Id, string Name, string? LayerSignature, double WidthFeet);

/// <summary>How the target type was resolved.</summary>
public enum TypeResolutionKind
{
    /// <summary>An existing type of the target category is used.</summary>
    Existing,

    /// <summary>A new type is created by duplicating a seed type of the target category.</summary>
    Create,

    /// <summary>No type can be used; the slab is not converted.</summary>
    Blocked,
}

/// <summary>The outcome of type resolution.</summary>
/// <param name="Kind">Existing, create or blocked.</param>
/// <param name="TypeId">The existing type's id, for <see cref="TypeResolutionKind.Existing"/>.</param>
/// <param name="TargetName">Name of the type used or created.</param>
/// <param name="Note">Why ("name match", "will create type 'X'", or the blocking reason).</param>
public sealed record TypeResolution(TypeResolutionKind Kind, long? TypeId, string TargetName, string Note);

/// <summary>Chooses the target type of a slab conversion.</summary>
/// <remarks>
/// Ported from Convert Slab 1.4.1 <c>resolve_type</c>. Floors and foundation slabs are separate
/// system families, so the same type name may exist in both: candidates are the target
/// category's types only.
/// </remarks>
public static class SlabTypeResolver
{
    /// <summary>Resolves the target type for a slab of <paramref name="from"/> kind with <paramref name="source"/> type.</summary>
    /// <param name="source">The slab's current type.</param>
    /// <param name="from">The slab's current kind.</param>
    /// <param name="candidates">Every type of the target category.</param>
    /// <param name="settings">Naming mode and fallbacks.</param>
    public static TypeResolution Resolve(SlabTypeInfo source, SlabKind from, IReadOnlyList<SlabTypeInfo> candidates, SlabConvertSettings settings)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(settings);

        var wanted = settings.TypeNameMode == TypeNameMode.Same ? source.Name : ConventionalName(source.Name, settings.RuleFor(from));

        var byName = candidates.FirstOrDefault(t => SameName(t.Name, wanted));
        if (byName is not null)
        {
            return new TypeResolution(TypeResolutionKind.Existing, byName.Id, byName.Name, "name match");
        }

        if (settings.TypeNameMode == TypeNameMode.Convention)
        {
            if (source.LayerSignature is not null)
            {
                var identical = candidates.FirstOrDefault(t => t.LayerSignature == source.LayerSignature);
                if (identical is not null)
                {
                    return new TypeResolution(TypeResolutionKind.Existing, identical.Id, identical.Name, "identical layers");
                }
            }

            if (!settings.RequireIdenticalLayers)
            {
                var tolerance = Length.MmToFeet(settings.ThicknessToleranceMm);
                var best = candidates
                    .Select(t => (Type: t, Gap: Math.Abs(t.WidthFeet - source.WidthFeet)))
                    .Where(c => c.Gap <= tolerance)
                    .OrderBy(c => c.Gap)
                    .Select(c => c.Type)
                    .FirstOrDefault();
                if (best is not null)
                {
                    var note = string.Create(CultureInfo.InvariantCulture, $"thickness match ({Length.FeetToMm(source.WidthFeet):0.0} mm)");
                    return new TypeResolution(TypeResolutionKind.Existing, best.Id, best.Name, note);
                }
            }
        }

        // Same mode has deliberately no structure/thickness fallback: matching an existing type
        // under a DIFFERENT name is exactly what 1:1 naming is meant to avoid. Create instead.
        if (!settings.CreateMissingTypes)
        {
            var reason = settings.TypeNameMode == TypeNameMode.Same
                ? $"no type named '{wanted}' and creation disabled"
                : "no matching type and creation disabled";
            return new TypeResolution(TypeResolutionKind.Blocked, null, wanted, reason);
        }

        if (candidates.Count == 0)
        {
            return new TypeResolution(TypeResolutionKind.Blocked, null, wanted,
                $"no type exists in the target category - create one {from.Opposite().DisplayName()} type first");
        }

        return new TypeResolution(TypeResolutionKind.Create, null, wanted, $"will create type '{wanted}'");
    }

    /// <summary>Applies <paramref name="rule"/>: strip the first matching prefix and suffix, then add the new ones.</summary>
    public static string ConventionalName(string sourceName, TypeNameRule rule)
    {
        ArgumentNullException.ThrowIfNull(sourceName);
        ArgumentNullException.ThrowIfNull(rule);
        var name = sourceName;
        var prefix = rule.StripPrefixes.FirstOrDefault(p => p.Length > 0 && name.StartsWith(p, StringComparison.OrdinalIgnoreCase));
        if (prefix is not null)
        {
            name = name[prefix.Length..];
        }

        var suffix = rule.StripSuffixes.FirstOrDefault(s => s.Length > 0 && name.EndsWith(s, StringComparison.OrdinalIgnoreCase));
        if (suffix is not null)
        {
            name = name[..^suffix.Length];
        }

        return rule.Prefix + name.Trim() + rule.Suffix;
    }

    /// <summary>
    /// <paramref name="desired"/>, or "desired 2", "desired 3"... the first not in
    /// <paramref name="existing"/> (compared trimmed and case-insensitively).
    /// </summary>
    public static string UniqueName(string desired, IEnumerable<string> existing)
    {
        ArgumentNullException.ThrowIfNull(desired);
        ArgumentNullException.ThrowIfNull(existing);
        var taken = existing.Select(Normalise).ToHashSet(StringComparer.Ordinal);
        var name = desired;
        for (var n = 2; taken.Contains(Normalise(name)); n++)
        {
            name = string.Create(CultureInfo.InvariantCulture, $"{desired} {n}");
        }

        return name;
    }

    /// <summary>True when two type names are the same, ignoring case and surrounding spaces.</summary>
    public static bool SameName(string a, string b) => string.Equals(Normalise(a), Normalise(b), StringComparison.Ordinal);

    private static string Normalise(string name) => (name ?? string.Empty).Trim().ToUpperInvariant();
}
