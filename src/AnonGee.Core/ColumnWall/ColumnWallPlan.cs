using System.Globalization;
using AnonGee.Core.Units;

namespace AnonGee.Core.ColumnWall;

/// <summary>
/// The pre-flight verdict for one column or wall: what it becomes, what blocks it, and what it
/// loses. Plain data, so the window can show and keep it while the user works in the model.
/// </summary>
/// <param name="Id">Element id.</param>
/// <param name="Kind">What it is now.</param>
/// <param name="SourceTypeName">Its current type name.</param>
/// <param name="TargetTypeName">The type it will get.</param>
/// <param name="Blockers">Reasons it cannot be converted; empty when it can.</param>
/// <param name="Warnings">What will be lost or needs checking.</param>
/// <param name="Infos">What will be carried over or created.</param>
public sealed record ColumnWallPlan(
    long Id,
    ColumnWallKind Kind,
    string SourceTypeName,
    string TargetTypeName,
    IReadOnlyList<string> Blockers,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<string> Infos)
{
    /// <summary>True when the element will not be converted.</summary>
    public bool IsBlocked => Blockers.Count > 0;

    /// <summary>"[BLOCKED]", "[!]" or "[ok]".</summary>
    public string Flag => IsBlocked ? "[BLOCKED]" : Warnings.Count > 0 ? "[!]" : "[ok]";

    /// <summary>"[ok] 12345  Column 'C 300x1500' → Wall 'SW 300'".</summary>
    public string Label => string.Create(CultureInfo.InvariantCulture,
        $"{Flag} {Id}  {Kind.ShortName()} '{SourceTypeName}' → {Kind.Opposite().ShortName()} '{TargetTypeName}'");

    /// <summary>Blockers and warnings on one line, or the planned carry-overs when there are none.</summary>
    public string Detail => Blockers.Count + Warnings.Count > 0
        ? string.Join("; ", Blockers.Concat(Warnings))
        : string.Join("; ", Infos);
}

/// <summary>Which columns and walls qualify for a swap, as plain rules.</summary>
public static class ColumnWallRules
{
    /// <summary>
    /// Why a straight wall of <paramref name="lengthFeet"/> × <paramref name="thicknessFeet"/>
    /// may not become a column, or null when it may.
    /// </summary>
    public static string? WallBlocker(double lengthFeet, double thicknessFeet, ColumnWallSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (thicknessFeet <= 0 || lengthFeet <= 0)
        {
            return "wall has no size";
        }

        var ratio = lengthFeet / thicknessFeet;
        return ratio > settings.MaxWallLengthRatio + 1e-9
            ? string.Create(CultureInfo.InvariantCulture,
                $"{Mm(lengthFeet)} mm long is {ratio:0.#} x its {Mm(thicknessFeet)} mm thickness; only walls up to {settings.MaxWallLengthRatio:0.#} x become columns (change it in Options)")
            : null;
    }

    /// <summary>
    /// Why a column section may not become a wall under the optional ratio filter, or null when it may.
    /// </summary>
    public static string? ColumnBlocker(PlanSection section, ColumnWallSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (section.ShortSide <= 0)
        {
            return "column has no size";
        }

        return settings.MinColumnRatio is { } minimum && section.Ratio < minimum - 1e-9
            ? string.Create(CultureInfo.InvariantCulture,
                $"{Mm(section.LongSide)} x {Mm(section.ShortSide)} mm is only {section.Ratio:0.#} : 1; the filter in Options needs {minimum:0.#} : 1")
            : null;
    }

    private static string Mm(double feet) => Math.Round(Length.FeetToMm(feet)).ToString("0", CultureInfo.InvariantCulture);
}
