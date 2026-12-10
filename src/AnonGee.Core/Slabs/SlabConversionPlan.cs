using System.Globalization;
using AnonGee.Core.Units;

namespace AnonGee.Core.Slabs;

/// <summary>
/// The pre-flight verdict for one slab: what it becomes, what blocks it, and what it loses.
/// Plain data, so a window can show and keep it while the user works in the model.
/// </summary>
/// <param name="Id">Element id of the slab.</param>
/// <param name="Kind">Its current kind.</param>
/// <param name="SourceTypeName">Its current type name.</param>
/// <param name="TargetTypeName">The type it will get.</param>
/// <param name="Blockers">Reasons it cannot be converted; empty when it can.</param>
/// <param name="Warnings">What will be lost (tags, dimensions, hosted instances...).</param>
/// <param name="Infos">What will be carried over or created.</param>
public sealed record SlabConversionPlan(
    long Id,
    SlabKind Kind,
    string SourceTypeName,
    string TargetTypeName,
    IReadOnlyList<string> Blockers,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<string> Infos)
{
    /// <summary>True when the slab will not be converted.</summary>
    public bool IsBlocked => Blockers.Count > 0;

    /// <summary>"[BLOCKED]", "[!]" or "[ok]".</summary>
    public string Flag => IsBlocked ? "[BLOCKED]" : Warnings.Count > 0 ? "[!]" : "[ok]";

    /// <summary>"[ok] 12345  Floor 'A' → 'B'".</summary>
    public string Label => string.Create(CultureInfo.InvariantCulture,
        $"{Flag} {Id}  {Kind.ShortName()} '{SourceTypeName}' → '{TargetTypeName}'");

    /// <summary>Blockers and warnings on one line, or the planned carry-overs when there are none.</summary>
    public string Detail => Blockers.Count + Warnings.Count > 0
        ? string.Join("; ", Blockers.Concat(Warnings))
        : string.Join("; ", Infos);
}

/// <summary>Area, volume and Z extent of a slab, in Revit's internal units.</summary>
/// <param name="AreaSqft">Computed area, ft².</param>
/// <param name="VolumeCuft">Computed volume, ft³.</param>
/// <param name="MinZ">Bottom of the bounding box, ft (null without one).</param>
/// <param name="MaxZ">Top of the bounding box, ft (null without one).</param>
public sealed record SlabMeasure(double AreaSqft, double VolumeCuft, double? MinZ, double? MaxZ);

/// <summary>The regression check after a conversion: the new slab should match the old one.</summary>
/// <remarks>Ported from Convert Slab 1.4.1 <c>convert_one</c>, step 9.</remarks>
public static class GeometryDelta
{
    /// <summary>Relative area change above which a slab is flagged (0.1 %).</summary>
    public const double AreaTolerance = 0.001;

    /// <summary>Z change above which a slab is flagged, mm.</summary>
    public const double ZToleranceMm = 0.1;

    /// <summary>"area 0.0000 m2 / vol 0.0000 m3 / z 0.00 mm" and whether to flag it for manual checking.</summary>
    public static (string Text, bool Flagged) Compare(SlabMeasure before, SlabMeasure after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        const double M = Length.MillimetresPerFoot / 1000.0;
        var areaM2 = Math.Abs(after.AreaSqft - before.AreaSqft) * M * M;
        var volumeM3 = Math.Abs(after.VolumeCuft - before.VolumeCuft) * M * M * M;
        var dz = 0.0;
        if (before.MinZ is { } b0 && before.MaxZ is { } b1 && after.MinZ is { } a0 && after.MaxZ is { } a1)
        {
            dz = Math.Max(Math.Abs(Length.FeetToMm(a0 - b0)), Math.Abs(Length.FeetToMm(a1 - b1)));
        }

        var relative = before.AreaSqft > 1e-9 ? areaM2 / (before.AreaSqft * M * M) : 0.0;
        var text = string.Create(CultureInfo.InvariantCulture, $"area {areaM2:0.0000} m2 / vol {volumeM3:0.0000} m3 / z {dz:0.00} mm");
        return (text, relative > AreaTolerance || dz > ZToleranceMm);
    }
}
