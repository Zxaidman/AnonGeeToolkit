namespace AnonGee.Core.Inp;

/// <summary>What the model says about one loaded type, for picking the concrete one.</summary>
/// <param name="Id">The type's element id.</param>
/// <param name="Family">Family name ("" for system types).</param>
/// <param name="Name">Type name.</param>
/// <param name="MaterialIsConcrete">Its structural material (or a layer's) is concrete.</param>
/// <param name="HasSectionParameters">Columns and beams: it has <c>b</c> and <c>h</c>. Floors: it is a single, non-vertically-compound structure.</param>
public sealed record TypeFacts(long Id, string Family, string Name, bool MaterialIsConcrete, bool HasSectionParameters)
{
    /// <summary>"Family : Type", or the type name alone.</summary>
    public string Label => Family.Length > 0 ? $"{Family} : {Name}" : Name;
}

/// <summary>
/// FramewinToBIM's automatic type pick: whichever loaded type is concrete, so no manual type
/// selection is needed.
/// </summary>
/// <remarks>
/// Ported from <c>auto_pick_symbol</c> and <c>auto_pick_floor</c>. Layered and language
/// tolerant: a structural asset of class Concrete is the strongest sign (the caller decides
/// that), then a concrete word in the material, family or type name. Columns and beams must be
/// concrete at all to be picked, and favour types with <c>b</c> and <c>h</c>, because resizing
/// duplicates a type and sets exactly those; a steel section cannot be resized that way.
/// </remarks>
public static class ConcreteScore
{
    /// <summary>The words that mark something as concrete, lower case.</summary>
    public static readonly IReadOnlyList<string> Words = ["concrete", "rcc", "r.c.c", "conc", "cast-in-place", "castinplace"];

    /// <summary>True when any chunk contains a concrete word.</summary>
    public static bool TextIsConcrete(params string?[] chunks)
    {
        ArgumentNullException.ThrowIfNull(chunks);
        var text = string.Join(" ", chunks.Select(c => c ?? string.Empty)).ToLowerInvariant();
        return Words.Any(w => text.Contains(w, StringComparison.Ordinal));
    }

    /// <summary>
    /// The best concrete column or beam type, or null when none is concrete. Score: material 5,
    /// name 3, b/h 3; ties go to the one with b/h, then the shortest (most generic) name.
    /// </summary>
    public static TypeFacts? PickSection(IEnumerable<TypeFacts> types)
    {
        ArgumentNullException.ThrowIfNull(types);
        return types
            .Select(t => (Type: t, Named: TextIsConcrete(t.Family, t.Name)))
            .Where(t => t.Named || t.Type.MaterialIsConcrete)
            .Select(t => (t.Type, Score: (t.Type.MaterialIsConcrete ? 5 : 0) + (t.Named ? 3 : 0) + (t.Type.HasSectionParameters ? 3 : 0)))
            .OrderByDescending(t => t.Score)
            .ThenByDescending(t => t.Type.HasSectionParameters)
            .ThenBy(t => t.Type.Name.Length)
            .Select(t => t.Type)
            .FirstOrDefault();
    }

    /// <summary>
    /// The best floor type: concrete ones first, then by score (material 5, name 2, single layer
    /// 2). Never null when there is any floor type; <paramref name="isConcrete"/> says whether
    /// the pick is actually concrete, so the report can flag it.
    /// </summary>
    public static TypeFacts? PickFloor(IEnumerable<TypeFacts> types, out bool isConcrete)
    {
        ArgumentNullException.ThrowIfNull(types);
        var best = types
            .Select(t => (Type: t, Named: TextIsConcrete(t.Name)))
            .Select(t => (t.Type, Concrete: t.Named || t.Type.MaterialIsConcrete, Score: (t.Type.MaterialIsConcrete ? 5 : 0) + (t.Named ? 2 : 0) + (t.Type.HasSectionParameters ? 2 : 0)))
            .OrderByDescending(t => t.Concrete)
            .ThenByDescending(t => t.Score)
            .FirstOrDefault();
        isConcrete = best.Type is not null && best.Concrete;
        return best.Type;
    }
}
