using System.Globalization;

namespace AnonGee.Core.Levels;

/// <summary>Options for one detection run.</summary>
/// <param name="UnitHint">Unit set by hand (mm, cm, m, ft), or null to infer it from the set.</param>
/// <param name="RequireEvidence">A bare number needs a sign, unit, level word or two decimals to count.</param>
/// <param name="MergeToleranceMm">Two candidates this close are one level annotated twice.</param>
/// <param name="DatumOffsetMm">Subtracted from every value: 100000 turns RL 100.000 into 0.</param>
/// <param name="UsePositions">Cross-check written values against the text positions.</param>
public sealed record DetectionOptions(
    string? UnitHint = null,
    bool RequireEvidence = true,
    double MergeToleranceMm = 5.0,
    double DatumOffsetMm = 0.0,
    bool UsePositions = true);

/// <summary>
/// Turns a batch of drawing texts into level candidates: parse every line, settle one unit for
/// the whole set, cross-check against positions, and merge duplicates.
/// </summary>
/// <remarks>
/// Ported from AutoLevel's <c>textparse.py</c>. Two things make the detection "smart" rather than
/// a sweep: <b>unit inference over the whole set</b> (a bare <c>3.500</c> is 3.5 m or 3500 mm
/// depending on the drawing; one text cannot tell you, twelve can: the reading whose
/// storey-to-storey deltas land in the 1.5–9 m band wins), and the <b>position cross-check</b>
/// (written elevations must climb in step with the text positions at one constant scale; a text
/// that disagrees with its neighbours is flagged instead of silently creating a level in the
/// wrong place).
/// </remarks>
public static class ElevationDetector
{
    // A storey is between 1.5 m and 9 m in every building this tool will see; a building is
    // under 800 m. Those two facts are enough to pick the unit.
    private const double MinStoreyMm = 1500.0;
    private const double MaxStoreyMm = 9000.0;
    private const double MaxBuildingMm = 800000.0;

    private static readonly string[] CandidateUnits = ["mm", "m", "cm", "ft"];

    /// <summary>Runs the whole pipeline over <paramref name="entries"/>.</summary>
    public static DetectionResult Detect(IEnumerable<TextEntry>? entries, DetectionOptions? options = null)
    {
        options ??= new DetectionOptions();
        var result = new DetectionResult();
        var raw = new List<ElevationCandidate>();
        foreach (var entry in entries ?? [])
        {
            foreach (var line in ElevationText.SplitLines(entry.Text))
            {
                result.Scanned++;
                var candidate = ElevationText.ParseLine(line, requireEvidence: options.RequireEvidence, source: entry.Source);
                if (candidate is null)
                {
                    result.Rejected++;
                    continue;
                }

                candidate.X = entry.X;
                candidate.Y = entry.Y;
                raw.Add(candidate);
            }
        }

        if (raw.Count == 0)
        {
            result.Unit = options.UnitHint ?? "mm";
            result.UnitReason = "no elevation text found";
            return result;
        }

        var (unit, reason) = InferUnit(raw, options.UnitHint);
        result.Unit = unit;
        result.UnitReason = reason;

        var factor = ElevationText.UnitFactors[unit];
        foreach (var candidate in raw)
        {
            if (candidate.ExplicitUnit && candidate.Unit is not null)
            {
                candidate.ElevationMm *= ElevationText.UnitFactors[candidate.Unit];
            }
            else
            {
                candidate.ElevationMm *= factor;
            }

            candidate.ElevationMm -= options.DatumOffsetMm;
        }

        if (options.UsePositions)
        {
            var flagged = CrossCheckPositions(raw);
            if (flagged > 0)
            {
                result.Notes.Add(string.Create(CultureInfo.InvariantCulture, $"{flagged} text(s) sit where their written value says they shouldn't"));
            }
        }

        foreach (var candidate in MergeCandidates(raw, options.MergeToleranceMm))
        {
            result.Candidates.Add(candidate);
        }

        result.Notes.Add(string.Create(CultureInfo.InvariantCulture, $"read {result.Scanned} line(s), kept {result.Candidates.Count} level(s)"));
        result.Notes.Add(reason);
        return result;
    }

    /// <summary>
    /// Settles one unit for the whole detected set.
    /// </summary>
    /// <remarks>
    /// An explicit unit written on any text wins outright: a drawing that says <c>3.5 M</c> once
    /// is telling you how to read the rest of its numbers. Then a unit set by hand. Then the
    /// reading whose storey heights look most like storeys.
    /// </remarks>
    /// <returns>The unit key and a sentence saying why.</returns>
    public static (string Unit, string Reason) InferUnit(IReadOnlyList<ElevationCandidate> candidates, string? hint = null)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        var explicitCounts = new List<(string Unit, int Count)>();
        foreach (var candidate in candidates)
        {
            if (candidate.ExplicitUnit && candidate.Unit is { } unit)
            {
                var index = explicitCounts.FindIndex(e => e.Unit == unit);
                if (index < 0)
                {
                    explicitCounts.Add((unit, 1));
                }
                else
                {
                    explicitCounts[index] = (unit, explicitCounts[index].Count + 1);
                }
            }
        }

        if (explicitCounts.Count > 0)
        {
            var best = explicitCounts[0];
            foreach (var entry in explicitCounts)
            {
                if (entry.Count > best.Count)
                {
                    best = entry;
                }
            }

            if (best.Unit == "ftin")
            {
                // A drawing that writes 12'-6" is an imperial drawing: read its bare numbers as
                // feet, not as the millimetres that run resolved to.
                return ("ft", "the drawing writes feet and inches");
            }

            return (best.Unit, string.Create(CultureInfo.InvariantCulture, $"{best.Count} text(s) name their unit ({best.Unit})"));
        }

        if (!string.IsNullOrEmpty(hint) && ElevationText.UnitFactors.ContainsKey(hint))
        {
            return (hint, $"unit set to {hint} by hand");
        }

        var values = candidates.Select(c => c.ElevationMm).ToList();
        if (values.Count == 0)
        {
            return ("mm", "nothing to infer from");
        }

        var scored = CandidateUnits
            .Select((unit, order) => (Score: ScoreUnit(values, unit), Unit: unit, Order: order))
            .OrderBy(s => -s.Score)
            .ThenBy(s => s.Order)
            .ToList();
        var top = scored[0];
        if (top.Score < 0)
        {
            return ("mm", "no reading looked plausible — defaulted to mm");
        }

        if (scored.Count > 1 && Math.Abs(scored[1].Score - top.Score) < 0.001)
        {
            return (top.Unit, $"{top.Unit} and {scored[1].Unit} scored equally — took {top.Unit}");
        }

        return (top.Unit, $"storey heights read best as {top.Unit}");
    }

    /// <summary>
    /// Flags candidates whose written value fights their position on the sheet.
    /// </summary>
    /// <remarks>
    /// Given text positions, drawing y and true elevation are related by one constant, the
    /// drawing scale. That constant is fitted from the median of the pairwise slopes (robust to
    /// the outlier being hunted), then every candidate's implied elevation is compared with what
    /// it says. Anything off by more than <paramref name="toleranceRatio"/> of the total height
    /// (at least 50 mm) loses 35 confidence and gains a reason.
    /// </remarks>
    /// <returns>How many candidates were flagged.</returns>
    public static int CrossCheckPositions(IReadOnlyList<ElevationCandidate> candidates, double toleranceRatio = 0.06)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        var usable = candidates.Where(c => c.Y is not null).ToList();
        if (usable.Count < 3)
        {
            return 0;
        }

        var slopes = new List<double>();
        for (var i = 0; i < usable.Count; i++)
        {
            for (var j = i + 1; j < usable.Count; j++)
            {
                var dy = usable[j].Y!.Value - usable[i].Y!.Value;
                var de = usable[j].ElevationMm - usable[i].ElevationMm;
                if (Math.Abs(dy) > 1e-9 && Math.Abs(de) > 1e-9)
                {
                    slopes.Add(de / dy);
                }
            }
        }

        if (slopes.Count == 0)
        {
            return 0;
        }

        slopes.Sort();
        var scale = slopes[slopes.Count / 2];
        if (Math.Abs(scale) < 1e-12)
        {
            return 0;
        }

        var height = usable.Max(c => c.ElevationMm) - usable.Min(c => c.ElevationMm);
        if (height <= 0)
        {
            return 0;
        }

        var tolerance = Math.Max(height * toleranceRatio, 50.0);

        // Anchor on the median offset so a single bad text cannot drag the fit.
        var offsets = usable.Select(c => c.ElevationMm - (c.Y!.Value * scale)).OrderBy(o => o).ToList();
        var offset = offsets[offsets.Count / 2];

        var flagged = 0;
        foreach (var candidate in usable)
        {
            var implied = (candidate.Y!.Value * scale) + offset;
            candidate.PositionMm = implied;
            if (Math.Abs(implied - candidate.ElevationMm) > tolerance)
            {
                candidate.Confidence = Math.Max(5, candidate.Confidence - 35);
                candidate.Reasons.Add(string.Create(CultureInfo.InvariantCulture, $"position suggests {implied:F0} mm"));
                flagged++;
            }
        }

        return flagged;
    }

    /// <summary>
    /// Collapses candidates that describe the same level, lowest first.
    /// </summary>
    /// <remarks>
    /// Two texts 4 mm apart are the same slab annotated twice, not two levels. The
    /// better-evidenced name wins; a name always beats no name.
    /// </remarks>
    public static IReadOnlyList<ElevationCandidate> MergeCandidates(IEnumerable<ElevationCandidate> candidates, double toleranceMm = 5.0)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        var merged = new List<ElevationCandidate>();
        foreach (var candidate in candidates.OrderBy(c => c.ElevationMm))
        {
            if (merged.Count > 0 && Math.Abs(candidate.ElevationMm - merged[^1].ElevationMm) <= toleranceMm)
            {
                var kept = merged[^1];
                kept.Merged++;
                var betterName = candidate.Name.Length > 0 && kept.Name.Length == 0;
                if (betterName || (candidate.Confidence > kept.Confidence && (candidate.Name.Length > 0 || kept.Name.Length == 0)))
                {
                    kept.Name = candidate.Name.Length > 0 ? candidate.Name : kept.Name;
                    kept.Raw = candidate.Raw;
                    kept.SetReasons(candidate.Reasons);
                }

                kept.Confidence = Math.Min(100, Math.Max(kept.Confidence, candidate.Confidence) + 5);
                var agreed = string.Create(CultureInfo.InvariantCulture, $"agreed by {kept.Merged} texts");
                if (!kept.Reasons.Contains(agreed))
                {
                    kept.Reasons.Add(agreed);
                }

                continue;
            }

            merged.Add(candidate);
        }

        return merged;
    }

    /// <summary>How plausible is <paramref name="unit"/> as the reading of these raw magnitudes?</summary>
    private static double ScoreUnit(IReadOnlyList<double> values, string unit)
    {
        var factor = ElevationText.UnitFactors[unit];
        var converted = values.Select(v => Math.Round(v * factor, 3)).Distinct().OrderBy(v => v).ToList();
        if (converted.Count == 0)
        {
            return -1.0;
        }

        if (Math.Abs(converted[0]) > MaxBuildingMm || Math.Abs(converted[^1]) > MaxBuildingMm)
        {
            return -1.0;
        }

        var score = 0.0;
        if (converted.Count == 1)
        {
            // Nothing to compare against: judge the lone value on its own merits.
            var magnitude = Math.Abs(converted[0]);
            if (magnitude == 0.0)
            {
                return 1.0;
            }

            if (magnitude >= MinStoreyMm * 0.2 && magnitude <= MaxBuildingMm * 0.25)
            {
                score += 3.0;
            }

            return score;
        }

        var inside = 0;
        var deltas = converted.Count - 1;
        for (var i = 0; i < deltas; i++)
        {
            var delta = converted[i + 1] - converted[i];
            if (delta is >= MinStoreyMm and <= MaxStoreyMm)
            {
                inside++;
                score += 3.0;
            }
            else if (delta < MinStoreyMm * 0.5)
            {
                score -= 1.5; // Levels stacked implausibly close together.
            }
            else if (delta > MaxStoreyMm * 2)
            {
                score -= 2.0; // Storeys taller than any building has.
            }
        }

        if (inside == deltas)
        {
            score += 3.0;
        }

        var span = converted[^1] - converted[0];
        if (span > 0.0 && span <= MaxBuildingMm * 0.5)
        {
            score += 1.0;
        }

        return score;
    }
}
