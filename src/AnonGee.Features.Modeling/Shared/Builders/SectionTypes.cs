using AnonGee.Core.Diagnostics;
using AnonGee.Core.Structural;
using Autodesk.Revit.DB;
using RevitException = Autodesk.Revit.Exceptions.ApplicationException;

namespace AnonGee.Features.Modeling.Shared.Builders;

/// <summary>What differs between a column section and a beam section when one is found or made.</summary>
/// <param name="Category">Structural Columns or Structural Framing.</param>
/// <param name="Noun">"column" or "framing", as messages say it.</param>
/// <param name="TypesSheet">The workbook sheet that gives sizes.</param>
/// <param name="Standard">The standard family to suggest loading.</param>
/// <param name="FamilyHints">Folded family names a new type is preferably duplicated from, best first.</param>
public sealed record SectionCategory(BuiltInCategory Category, string Noun, string TypesSheet, string Standard, IReadOnlyList<string> FamilyHints)
{
    /// <summary>Structural columns.</summary>
    public static SectionCategory Columns { get; } = new(
        BuiltInCategory.OST_StructuralColumns, "column", "the TYPES sheet", "Concrete-Rectangular-Column",
        ["concreterectangularcolumn", "rectangularcolumn", "concretesquarecolumn", "rectangular", "concrete"]);

    /// <summary>Structural framing.</summary>
    public static SectionCategory Framing { get; } = new(
        BuiltInCategory.OST_StructuralFraming, "framing", "BEAM_TYPES", "Concrete-Rectangular Beam",
        ["concreterectangularbeam", "rectangularbeam", "rectangular", "concrete"]);
}

/// <summary>
/// Finds or makes a rectangular section type (column or beam) of a loaded family.
/// </summary>
/// <remarks>
/// <para>Ported from <c>structural/columns.py</c> and <c>structural/framing.py</c>
/// (<c>ensure_symbol</c>), which were the same function twice; and from the "{w} X {d}" type
/// helpers of BIM Generation and FramewinToBIM. Creating a type is not authoring a family: the
/// family has to be loaded already.</para>
/// <para><b>Only a type this call made is sized.</b> A run asking for 230 x 600 was once handed
/// the existing PB-230x450, set its depth to 600, and every plinth beam became 600 deep.</para>
/// <para>Nothing here opens a transaction; duplicating needs the caller's.</para>
/// </remarks>
public static class SectionTypes
{
    /// <summary>What a rectangular section's width is called, across real families, tried in order.</summary>
    public static readonly IReadOnlyList<string> WidthNames = ["b", "Width", "width", "w", "B", "W"];

    /// <summary>What its depth is called.</summary>
    public static readonly IReadOnlyList<string> DepthNames = ["h", "Depth", "depth", "d", "H", "D"];

    /// <summary>Loaded types of the category, sorted by "Family : Type".</summary>
    public static IReadOnlyList<(FamilySymbol Symbol, LoadedType Info)> Loaded(Document document, BuiltInCategory category)
    {
        ArgumentNullException.ThrowIfNull(document);
        return new FilteredElementCollector(document).OfCategory(category).OfClass(typeof(FamilySymbol)).Cast<FamilySymbol>()
            .Select(s => (s, new LoadedType($"{s.Family?.Name ?? string.Empty} : {s.Name}", s.Name, TypeMark(s), s.Id.Value)))
            .OrderBy(p => p.Item2.Label, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// The house type, found or made. <paramref name="houseName"/> (the NAMING sheet's render) is
    /// the identity; <paramref name="wanted"/> is the workbook's TypeMark. Requires a transaction
    /// when it has to create.
    /// </summary>
    public static (FamilySymbol? Symbol, string Note) Ensure(
        Document document, SectionCategory spec, string wanted, double? widthMm, double? depthMm,
        IDictionary<string, FamilySymbol> cache, string? houseName = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(cache);
        var label = string.IsNullOrEmpty(houseName) ? wanted : houseName;
        var key = ScheduleText.Fold(label);
        if (cache.TryGetValue(key, out var cached))
        {
            return (cached, string.Empty);
        }

        var loaded = Loaded(document, spec.Category);
        if (loaded.Count == 0)
        {
            return (null, $"this model has no structural {spec.Noun} family loaded. Load one - {spec.Standard} is the standard - and run this again");
        }

        var (index, chosen) = TypeNaming.Choose(loaded.Select(l => l.Info).ToList(), houseName, wanted);
        if (index is { } i)
        {
            var found = loaded[i].Symbol;
            TypeMaker.Activate(document, found);
            cache[key] = found;
            return (found, chosen);
        }

        if (widthMm is not > 0 || depthMm is not > 0)
        {
            return (null, $"no {spec.Noun} type called '{label}', and {spec.TypesSheet} does not give it a Width and a Depth, so one cannot be made");
        }

        var baseSymbol = Base(loaded, spec.FamilyHints);
        var result = TypeMaker.Duplicate(document, baseSymbol, label, wanted,
            accept: s => TypeMaker.Fits(s, [(WidthNames, widthMm), (DepthNames, depthMm)]));
        if (result.Symbol is not { } made)
        {
            return (null, $"no {spec.Noun} type called '{label}', and {result.Note}");
        }

        cache[key] = made;
        TypeMaker.Activate(document, made);
        if (!result.Made)
        {
            return (made, result.Note);
        }

        var (setWidth, setDepth) = TypeMaker.Size(made, WidthNames, widthMm, DepthNames, depthMm);
        TypeMaker.SetTypeMark(made, wanted);
        var built = $"created '{label}' at {ScheduleText.G(widthMm.Value)} x {ScheduleText.G(depthMm.Value)}";
        if (result.Note.Length > 0)
        {
            built = $"{built} - {result.Note}";
        }

        if (setWidth && setDepth)
        {
            return (made, built);
        }

        var what = !setWidth && !setDepth ? "size" : (!setWidth ? "width" : "depth");
        return (made, $"{built}, but could not set its {what}: the family does not use a parameter this recognises ({string.Join(", ", WidthNames)} / {string.Join(", ", DepthNames)}), so the type is the size the family came at");
    }

    /// <summary>The loaded type a new one is duplicated from: the first whose family matches a hint, else the first.</summary>
    public static FamilySymbol Base(IReadOnlyList<(FamilySymbol Symbol, LoadedType Info)> loaded, IReadOnlyList<string> hints)
    {
        ArgumentNullException.ThrowIfNull(loaded);
        ArgumentNullException.ThrowIfNull(hints);
        foreach (var hint in hints)
        {
            foreach (var (symbol, info) in loaded)
            {
                if (ScheduleText.Fold(info.Label).Contains(hint, StringComparison.Ordinal))
                {
                    return symbol;
                }
            }
        }

        return loaded[0].Symbol;
    }

    /// <summary>
    /// A type named exactly <paramref name="name"/> in the category, else one duplicated from
    /// <paramref name="baseSymbol"/> and sized to <paramref name="widthMm"/> x <paramref name="depthMm"/>.
    /// When Revit refuses the duplicate the base is used as it is and the note says so. This is
    /// the .inp tools' rule: the name is the size, so a found type is used unsized. Requires a
    /// transaction when it has to create.
    /// </summary>
    public static (FamilySymbol Symbol, string? Note) Sized(
        Document document, BuiltInCategory category, FamilySymbol baseSymbol, string name, double widthMm, double depthMm, IDictionary<string, FamilySymbol> cache)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(baseSymbol);
        ArgumentNullException.ThrowIfNull(cache);
        if (cache.TryGetValue(name, out var cached))
        {
            return (cached, null);
        }

        var existing = new FilteredElementCollector(document).OfCategory(category).OfClass(typeof(FamilySymbol)).Cast<FamilySymbol>()
            .OrderBy(s => s.Family?.Id == baseSymbol.Family?.Id ? 0 : 1)
            .FirstOrDefault(s => s.Name == name);
        if (existing is not null)
        {
            TypeMaker.Activate(document, existing);
            cache[name] = existing;
            return (existing, null);
        }

        FamilySymbol made;
        try
        {
            made = (FamilySymbol)baseSymbol.Duplicate(name);
        }
        catch (RevitException ex)
        {
            FileLog.Info($"Section type '{name}' not created: {ex.Message}");
            TypeMaker.Activate(document, baseSymbol);
            cache[name] = baseSymbol;
            return (baseSymbol, $"Revit would not create a type called '{name}' ({ex.Message}); '{baseSymbol.Name}' was used as it is");
        }

        var (setWidth, setDepth) = TypeMaker.Size(made, WidthNames, widthMm, DepthNames, depthMm);
        TypeMaker.Activate(document, made);
        cache[name] = made;
        return (made, setWidth && setDepth ? null : $"created '{name}' but its family does not use b/h (or Width/Depth), so it is the size the family came at");
    }

    private static string TypeMark(Element symbol) =>
        symbol.get_Parameter(BuiltInParameter.ALL_MODEL_TYPE_MARK)?.AsString() ?? string.Empty;
}
