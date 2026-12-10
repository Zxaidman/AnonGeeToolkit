using System.Globalization;
using AnonGee.Core.Units;

namespace AnonGee.Core.DistanceRounding;

/// <summary>An element's extent along a measuring axis, in feet: its two faces and its centre.</summary>
/// <param name="Low">Smallest projection (one face).</param>
/// <param name="High">Largest projection (the other face).</param>
/// <param name="Centre">Centre (location point or line; walls: core centreline).</param>
public readonly record struct AxisSpan(double Low, double High, double Centre)
{
    /// <summary>A span of zero width, for a picked point or a grid line.</summary>
    public static AxisSpan At(double value) => new(value, value, value);
}

/// <summary>What the check concluded for one element.</summary>
public enum DistanceStatus
{
    /// <summary>Already on a rounded value.</summary>
    Ok,

    /// <summary>Off by no more than the maximum shift: offered for correction.</summary>
    Fix,

    /// <summary>Off by more than the maximum shift: reported, never moved automatically.</summary>
    Review,

    /// <summary>Face gap under 1 mm: the elements touch, nothing to round.</summary>
    Touching,

    /// <summary>Not measured (pinned, grouped, linked, no geometry...).</summary>
    Skipped,
}

/// <summary>One element measured from its group's datum.</summary>
/// <param name="Id">Element id.</param>
/// <param name="Category">Category name.</param>
/// <param name="Group">Index of the direction group it was measured in.</param>
/// <param name="Cluster">Join cluster index, or -1.</param>
/// <param name="CurrentMm">Measured distance, mm (unsigned).</param>
/// <param name="TargetMm">Rounded distance, mm.</param>
/// <param name="DeltaMm">Target minus current, mm.</param>
/// <param name="Side">+1 when the element lies on the positive side of the datum along the axis, else -1.</param>
/// <param name="Status">Outcome.</param>
/// <param name="SkipReason">Why it was skipped, for <see cref="DistanceStatus.Skipped"/>.</param>
public sealed record DistanceRow(
    long Id,
    string Category,
    int Group,
    int Cluster,
    double CurrentMm,
    double TargetMm,
    double DeltaMm,
    int Side,
    DistanceStatus Status,
    string? SkipReason = null)
{
    /// <summary>"FIX", "REVIEW - beyond max shift", "SKIP - pinned"...</summary>
    public string StatusText => Status switch
    {
        DistanceStatus.Ok => "OK",
        DistanceStatus.Fix => "FIX",
        DistanceStatus.Review => "REVIEW - beyond max shift",
        DistanceStatus.Touching => "TOUCHING - not corrected",
        _ => "SKIP - " + (SkipReason ?? "unknown"),
    };

    /// <summary>False for skipped and touching rows, which have no target.</summary>
    public bool HasTarget => Status is DistanceStatus.Ok or DistanceStatus.Fix or DistanceStatus.Review;

    /// <summary>"1234.567" or "-" when there is no target.</summary>
    public string TargetText => HasTarget ? TargetMm.ToString("0.000", CultureInfo.InvariantCulture) : "-";

    /// <summary>"+0.433" or "-" when there is no target.</summary>
    public string DeltaText => HasTarget ? DeltaMm.ToString("+0.000;-0.000;0.000", CultureInfo.InvariantCulture) : "-";

    /// <summary>"1234.567".</summary>
    public string CurrentText => CurrentMm.ToString("0.000", CultureInfo.InvariantCulture);
}

/// <summary>Measures one element against its datum and decides what to do with it.</summary>
/// <remarks>Ported from RoundElementDist 1.1.0 <c>main</c>, step 4.</remarks>
public static class DistanceCheck
{
    /// <summary>A row for an element that could not be measured.</summary>
    public static DistanceRow Skip(long id, string category, int group, int cluster, string reason) =>
        new(id, category, group, cluster, 0, 0, 0, 1, DistanceStatus.Skipped, reason);

    /// <summary>Measures <paramref name="target"/> from <paramref name="datum"/> under <paramref name="settings"/>.</summary>
    public static DistanceRow Measure(long id, string category, int group, int cluster, AxisSpan datum, AxisSpan target, DistanceRoundingSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var side = target.Centre - datum.Centre >= 0 ? 1 : -1;

        // Face to face measures the gap between the facing faces: the target's near face to
        // the datum's far face on that side.
        var currentFeet = settings.Reference == DistanceReference.FaceToFace
            ? (side > 0 ? target.Low - datum.High : target.High - datum.Low)
            : target.Centre - datum.Centre;
        var current = Math.Abs(Length.FeetToMm(currentFeet));

        if (settings.Reference == DistanceReference.FaceToFace && current < DistanceRoundingSettings.TouchingBelowMm)
        {
            return new DistanceRow(id, category, group, cluster, current, 0, 0, side, DistanceStatus.Touching);
        }

        var rounded = settings.RoundTarget(current);
        var delta = rounded - current;
        var status = Math.Abs(delta) <= DistanceRoundingSettings.IgnoreBelowMm
            ? DistanceStatus.Ok
            : Math.Abs(delta) > settings.MaxShiftMm ? DistanceStatus.Review : DistanceStatus.Fix;
        return new DistanceRow(id, category, group, cluster, current, rounded, delta, side, status);
    }
}
