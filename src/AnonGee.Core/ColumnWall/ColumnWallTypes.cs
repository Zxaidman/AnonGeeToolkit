using System.Globalization;
using AnonGee.Core.Slabs;
using AnonGee.Core.Text;
using AnonGee.Core.Units;

namespace AnonGee.Core.ColumnWall;

/// <summary>A basic wall type as the resolver sees it.</summary>
/// <param name="Id">Element id of the type.</param>
/// <param name="Name">Type name.</param>
/// <param name="ThicknessFeet">Total width, ft.</param>
/// <param name="Material">Material of its structural layer (or its only layer), or null.</param>
public sealed record WallTypeInfo(long Id, string Name, double ThicknessFeet, string? Material);

/// <summary>A rectangular structural column type as the resolver sees it.</summary>
/// <param name="Id">Element id of the type.</param>
/// <param name="Name">Type name.</param>
/// <param name="Family">Family name.</param>
/// <param name="WidthFeet">Section width (the family's b), ft.</param>
/// <param name="DepthFeet">Section depth (the family's h), ft.</param>
/// <param name="Material">Structural material, or null.</param>
public sealed record ColumnTypeInfo(long Id, string Name, string Family, double WidthFeet, double DepthFeet, string? Material);

/// <summary>
/// Picks or names the target type of a column ↔ wall swap. The size decides: a column of
/// 300 × 1500 needs a 300 mm wall type, a 300 mm wall 1200 long needs a 1200 × 300 column type.
/// </summary>
public static class ColumnWallTypes
{
    /// <summary>Tokens a name pattern may hold.</summary>
    public const string TypeNameTokens = "{t} thickness, {b} width, {h} depth (all mm), {material}, {source} source type name";

    /// <summary>
    /// Fills <paramref name="pattern"/>: {t}, {b}, {h} in whole millimetres, {material} and
    /// {source}. Unknown tokens stay as typed. The result is made safe for a Revit type name.
    /// </summary>
    public static string FormatName(string pattern, double? thicknessFeet, double? widthFeet, double? depthFeet, string? material, string? source)
    {
        var text = string.IsNullOrWhiteSpace(pattern) ? "{source}" : pattern;
        text = text.Replace("{t}", Mm(thicknessFeet), StringComparison.OrdinalIgnoreCase)
            .Replace("{b}", Mm(widthFeet), StringComparison.OrdinalIgnoreCase)
            .Replace("{h}", Mm(depthFeet), StringComparison.OrdinalIgnoreCase)
            .Replace("{material}", material ?? string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("{source}", source ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        var safe = ElementNames.Sanitise(text);
        return safe.Length > 0 ? safe : "Converted";
    }

    /// <summary>The wall type for a section <paramref name="thicknessFeet"/> thick.</summary>
    /// <param name="thicknessFeet">Wanted wall thickness, ft.</param>
    /// <param name="material">The source's structural material, or null.</param>
    /// <param name="sourceName">The source type's name, for the {source} token.</param>
    /// <param name="candidates">Every basic wall type in the model.</param>
    /// <param name="settings">Naming pattern, tolerance, material rule.</param>
    public static TypeResolution ResolveWall(double thicknessFeet, string? material, string sourceName, IReadOnlyList<WallTypeInfo> candidates, ColumnWallSettings settings)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(settings);
        var tolerance = Length.MmToFeet(settings.SizeToleranceMm);
        var wanted = FormatName(settings.WallTypeNamePattern, thicknessFeet, null, null, material, sourceName);
        var sized = candidates.Where(t => Math.Abs(t.ThicknessFeet - thicknessFeet) <= tolerance).ToList();
        var match = Choose(sized, t => t.Name, t => t.Material, wanted, material, settings.MatchMaterial);
        if (match is not null)
        {
            return new TypeResolution(TypeResolutionKind.Existing, match.Id, match.Name, $"wall type '{match.Name}' ({Mm(match.ThicknessFeet)} mm)");
        }

        return CreateOrBlock(wanted, candidates.Select(t => t.Name), settings, $"no {Mm(thicknessFeet)} mm wall type{MaterialClause(material, settings)}");
    }

    /// <summary>
    /// The column type for a section <paramref name="widthFeet"/> × <paramref name="depthFeet"/>.
    /// A type with the sides the other way round also fits; <c>QuarterTurn</c> then says the
    /// column must be turned by 90° to sit the same way.
    /// </summary>
    public static (TypeResolution Resolution, bool QuarterTurn) ResolveColumn(
        double widthFeet, double depthFeet, string? material, string sourceName, IReadOnlyList<ColumnTypeInfo> candidates, ColumnWallSettings settings)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(settings);
        var tolerance = Length.MmToFeet(settings.SizeToleranceMm);
        var wanted = FormatName(settings.ColumnTypeNamePattern, depthFeet, widthFeet, depthFeet, material, sourceName);
        bool Fits(ColumnTypeInfo t, bool turned) => turned
            ? Math.Abs(t.WidthFeet - depthFeet) <= tolerance && Math.Abs(t.DepthFeet - widthFeet) <= tolerance
            : Math.Abs(t.WidthFeet - widthFeet) <= tolerance && Math.Abs(t.DepthFeet - depthFeet) <= tolerance;

        var straight = Choose(candidates.Where(t => Fits(t, false)).ToList(), t => t.Name, t => t.Material, wanted, material, settings.MatchMaterial);
        if (straight is not null)
        {
            return (new TypeResolution(TypeResolutionKind.Existing, straight.Id, straight.Name, $"column type '{straight.Family}: {straight.Name}'"), false);
        }

        var turned = Choose(candidates.Where(t => Fits(t, true)).ToList(), t => t.Name, t => t.Material, wanted, material, settings.MatchMaterial);
        if (turned is not null)
        {
            return (new TypeResolution(TypeResolutionKind.Existing, turned.Id, turned.Name, $"column type '{turned.Family}: {turned.Name}', turned 90°"), true);
        }

        var size = $"{Mm(widthFeet)} x {Mm(depthFeet)}";
        return (CreateOrBlock(wanted, candidates.Select(t => t.Name), settings, $"no {size} mm column type{MaterialClause(material, settings)}"), false);
    }

    /// <summary>Whole millimetres, or empty.</summary>
    public static string Mm(double? feet) =>
        feet is { } value ? Math.Round(Length.FeetToMm(value)).ToString("0", CultureInfo.InvariantCulture) : string.Empty;

    /// <summary>
    /// Among same-size types: the one named like the pattern, else one with the same material,
    /// else (when material need not match) the first.
    /// </summary>
    private static T? Choose<T>(List<T> sized, Func<T, string> name, Func<T, string?> materialOf, string wanted, string? material, bool matchMaterial)
        where T : class
    {
        bool SameMaterial(T t) => material is null || string.Equals(materialOf(t), material, StringComparison.OrdinalIgnoreCase);
        var eligible = matchMaterial ? sized.Where(SameMaterial).ToList() : sized;
        return eligible.FirstOrDefault(t => ElementNames.Same(name(t), wanted))
            ?? eligible.FirstOrDefault(SameMaterial)
            ?? eligible.FirstOrDefault();
    }

    private static TypeResolution CreateOrBlock(string wanted, IEnumerable<string> existing, ColumnWallSettings settings, string missing)
    {
        if (!settings.CreateMissingTypes)
        {
            return new TypeResolution(TypeResolutionKind.Blocked, null, "?", $"{missing} (creating types is off)");
        }

        var name = ElementNames.Unique(wanted, existing);
        return new TypeResolution(TypeResolutionKind.Create, null, name, $"will create type '{name}'");
    }

    private static string MaterialClause(string? material, ColumnWallSettings settings) =>
        settings.MatchMaterial && material is not null ? $" in {material}" : string.Empty;
}
