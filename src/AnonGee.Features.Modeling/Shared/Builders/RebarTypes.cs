using AnonGee.Core.Structural;
using AnonGee.Core.Units;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;

namespace AnonGee.Features.Modeling.Shared.Builders;

/// <summary>
/// Finds the rebar bar, hook and cover types a schedule names. Reads only.
/// </summary>
/// <remarks>
/// <para>Ported from <c>structural/rebar_types.py</c>. The matching rules live in
/// <see cref="TypeMatcher"/> (Core) so they are tested without Revit.</para>
/// <para>Nothing here creates a bar type: a wrongly named type in someone's model and a
/// wrongly named bar in their schedule is worse than saying "this is missing" and stopping.</para>
/// </remarks>
public static class RebarTypes
{
    /// <summary>Every loaded <see cref="RebarBarType"/>, sorted by diameter then name.</summary>
    public static IReadOnlyList<SizedType> BarTypes(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return TypeMatcher.Sort(new FilteredElementCollector(document).OfClass(typeof(RebarBarType))
            .Cast<RebarBarType>()
            .Select(t => new SizedType(t.Name, t.Id.Value, BarDiameterMm(t))));
    }

    /// <summary>
    /// A bar type's diameter in millimetres, or null. The nominal diameter is what a schedule
    /// means; the model diameter is asked second because on some templates it is the only one
    /// filled in.
    /// </summary>
    public static double? BarDiameterMm(Element barType)
    {
        ArgumentNullException.ThrowIfNull(barType);
        foreach (var builtIn in new[] { BuiltInParameter.REBAR_BAR_DIAMETER, BuiltInParameter.REBAR_MODEL_BAR_DIAMETER })
        {
            var parameter = barType.get_Parameter(builtIn);
            if (parameter is { HasValue: true, StorageType: StorageType.Double })
            {
                return Length.FeetToMm(parameter.AsDouble());
            }
        }

        return null;
    }

    /// <summary>The best bar type for a scheduled bar (name first, then diameter), or null.</summary>
    public static ElementId? MatchBarType(Document document, double? diameterMm, string? nameHint) =>
        TypeMatcher.MatchBar(BarTypes(document), diameterMm, nameHint) is { } found ? new ElementId(found.Id) : null;

    /// <summary>Every loaded <see cref="RebarHookType"/> by name.</summary>
    public static IReadOnlyList<(string Name, ElementId Id)> HookTypes(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return new FilteredElementCollector(document).OfClass(typeof(RebarHookType))
            .Select(e => (e.Name, e.Id))
            .OrderBy(t => t.Name, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>A hook type by name (case-insensitive), or null. No hook is a legitimate answer.</summary>
    public static ElementId? MatchHookType(Document document, string? nameHint)
    {
        var wanted = (nameHint ?? string.Empty).Trim();
        if (wanted.Length == 0)
        {
            return null;
        }

        return HookTypes(document)
            .Where(t => string.Equals(t.Name.Trim(), wanted, StringComparison.OrdinalIgnoreCase))
            .Select(t => t.Id)
            .FirstOrDefault();
    }

    /// <summary>Every loaded <see cref="RebarCoverType"/>, sorted by distance then name.</summary>
    public static IReadOnlyList<SizedType> CoverTypes(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return TypeMatcher.Sort(new FilteredElementCollector(document).OfClass(typeof(RebarCoverType))
            .Cast<RebarCoverType>()
            .Select(t => new SizedType(t.Name, t.Id.Value, Length.FeetToMm(t.CoverDistance))));
    }

    /// <summary>
    /// The cover type the caller means, or null. With <paramref name="nameHint"/> the name must
    /// match too (null then means "create it"); without, the nearest value within tolerance.
    /// </summary>
    public static ElementId? MatchCoverType(Document document, double? coverMm, double toleranceMm = TypeMatcher.CoverToleranceMm, string? nameHint = null) =>
        TypeMatcher.MatchCover(CoverTypes(document), coverMm, toleranceMm, nameHint) is { } found ? new ElementId(found.Id) : null;

    /// <summary>Which scheduled cover values no loaded cover type provides, ascending.</summary>
    public static IReadOnlyList<double> UnresolvedCoverTypes(Document document, IEnumerable<double?> valuesMm)
    {
        ArgumentNullException.ThrowIfNull(valuesMm);
        var types = CoverTypes(document);
        return valuesMm.Where(v => v is not null).Select(v => v!.Value).Distinct().Order()
            .Where(v => TypeMatcher.MatchCover(types, v) is null)
            .ToList();
    }
}
