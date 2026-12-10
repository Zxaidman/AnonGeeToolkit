using System.Globalization;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Units;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using RevitException = Autodesk.Revit.Exceptions.ApplicationException;

namespace AnonGee.Features.Modeling.Shared.Builders;

/// <summary>One handle tied to a cover face: what the report shows for a varying set.</summary>
/// <param name="Handle">The handle type, for example "StartOfBar".</param>
/// <param name="Face">The host face type the constraint targets, or "".</param>
/// <param name="GapMm">Signed distance to the cover in mm, or null when Revit would not say.</param>
public sealed record ConstrainedFace(string Handle, string Face, double? GapMm);

/// <summary>
/// Ties a shape-driven bar to its host's cover, so the host stays in charge: widen the
/// footing or change its cover and the reinforcement follows.
/// </summary>
/// <remarks>
/// <para>Ported from <c>structural/rebar_constraints.py</c> (0.3.0). Never opens a transaction.</para>
/// <para><b>Shape-driven and free-form rebar have different constraint APIs.</b>
/// <c>RebarConstraint.Create</c> is free-form only. For shape-driven bars Revit offers
/// candidates per handle and the caller picks one.</para>
/// <para><b>Nearest, not first.</b> A pad offers a cover candidate for every face, so the first
/// one answering <c>IsToCover()</c> is whichever face Revit listed first; on the gable end of a
/// non-rectangular pad that is never the sloping edge, and the varying set then has nothing to
/// vary along. <c>GetDistanceToTargetCover()</c> picks the face the handle is actually at,
/// compared by absolute value because the distance is signed.</para>
/// <para><b>Committing the choice.</b> Revit 2025 has <c>SetPreferredConstraintForHandle</c>,
/// which a real run showed to be the call that takes; 2026 and later only have
/// <c>SetPreferredConstraint</c>. Verify on 2026/2027 that the preferred constraint sticks.</para>
/// <para>A bar that cannot be constrained is still a bar in the right place; what is lost is the
/// automatic updating. So every failure here becomes a note, never an exception.</para>
/// </remarks>
public static class RebarConstraints
{
    /// <summary>
    /// A handle this close (mm) to its cover is on it, and the constraint is set to zero so the
    /// model carries a round number. Further is a real offset (a second layer sits a bar
    /// diameter off its cover) and is left alone.
    /// </summary>
    public const double SnapToleranceMm = 1.0;

    /// <summary>True for bars from <c>CreateFromCurves</c>; free-form bars take the other API.</summary>
    public static bool IsShapeDriven(Rebar rebar)
    {
        ArgumentNullException.ThrowIfNull(rebar);
        return rebar.IsRebarShapeDriven();
    }

    /// <summary>A candidate's signed distance to the cover it targets in mm, or null.</summary>
    public static double? DistanceToCoverMm(RebarConstraint constraint)
    {
        ArgumentNullException.ThrowIfNull(constraint);
        try
        {
            return Length.FeetToMm(constraint.GetDistanceToTargetCover());
        }
        catch (RevitException ex)
        {
            FileLog.Info($"RC constraints: distance to cover unavailable: {ex.Message}");
            return null;
        }
    }

    /// <summary>Which host face a candidate targets, as text, or "". For the report only.</summary>
    public static string TargetFace(RebarConstraint constraint)
    {
        ArgumentNullException.ThrowIfNull(constraint);
        try
        {
            return constraint.GetRebarConstraintTargetHostFaceType().ToString();
        }
        catch (RevitException)
        {
            // Not a host-face or cover constraint: nothing to name.
            return string.Empty;
        }
    }

    /// <summary>What this bar's handles are tied to, as plain text. A diagnostic for the probe.</summary>
    public static string Describe(Rebar rebar)
    {
        ArgumentNullException.ThrowIfNull(rebar);
        var manager = rebar.GetRebarConstraintsManager();
        if (manager is null)
        {
            return "  this build exposes no rebar constraints manager";
        }

        var lines = new List<string> { $"  shape-driven: {(IsShapeDriven(rebar) ? "True" : "False")}" };
        foreach (var handle in manager.GetAllHandles())
        {
            var name = HandleName(handle);
            RebarConstraint? constraint;
            try
            {
                constraint = manager.GetCurrentConstraintOnHandle(handle);
            }
            catch (RevitException ex)
            {
                lines.Add($"  {name}: GetCurrentConstraintOnHandle: {ex.Message}");
                continue;
            }

            if (constraint is null)
            {
                lines.Add($"  {name}: unconstrained");
                continue;
            }

            var face = TargetFace(constraint);
            var gap = DistanceToCoverMm(constraint);
            lines.Add(string.Create(CultureInfo.InvariantCulture,
                $"  {name}: {(constraint.IsToCover() ? "cover" : "face")}{(face.Length > 0 ? $" ({face})" : string.Empty)}{(gap is null ? string.Empty : $" at {gap.Value:+0.0;-0.0;+0.0} mm")}"));
        }

        return string.Join("\n", lines);
    }

    /// <summary>
    /// Ties every handle (or those whose type name contains one of
    /// <paramref name="handleNames"/>) to the cover face it already sits on.
    /// </summary>
    /// <returns>How many handles took, notes on what did not, and what was tied to what.</returns>
    public static (int Applied, IReadOnlyList<string> Notes, IReadOnlyList<ConstrainedFace> Faces) ConstrainToCover(
        Rebar rebar, Element host, IReadOnlyCollection<string>? handleNames = null, double snapToleranceMm = SnapToleranceMm)
    {
        ArgumentNullException.ThrowIfNull(rebar);
        ArgumentNullException.ThrowIfNull(host);
        var manager = rebar.GetRebarConstraintsManager();
        if (manager is null)
        {
            return (0, ["no constraints manager on this build"], []);
        }

        if (!IsShapeDriven(rebar))
        {
            return (0, ["this bar is free-form; it needs the other constraint API"], []);
        }

        var applied = 0;
        var notes = new List<string>();
        var faces = new List<ConstrainedFace>();
        foreach (var handle in manager.GetAllHandles())
        {
            var name = HandleName(handle);
            if (handleNames is { Count: > 0 } && !handleNames.Any(w => name.Contains(w, StringComparison.Ordinal)))
            {
                continue;
            }

            IList<RebarConstraint> candidates;
            try
            {
                candidates = manager.GetConstraintCandidatesForHandle(handle, host.Id);
            }
            catch (RevitException ex)
            {
                notes.Add($"{name}: GetConstraintCandidatesForHandle: {ex.Message}");
                continue;
            }

            if (candidates is null || candidates.Count == 0)
            {
                notes.Add($"{name}: Revit offered no constraint to this host");
                continue;
            }

            var (chosen, gap) = NearestCoverCandidate(candidates);
            if (chosen is null)
            {
                chosen = candidates[0];
                notes.Add($"{name}: no cover candidate; tied to a face instead");
            }
            else if (gap is { } g && Math.Abs(g) <= snapToleranceMm)
            {
                // Already on the cover: say so exactly, rather than leaving a fraction of a
                // millimetre in a parameter someone has to read.
                try
                {
                    chosen.SetDistanceToTargetCover(0.0);
                    gap = 0.0;
                }
                catch (RevitException ex)
                {
                    FileLog.Info($"RC constraints: could not snap {name} to cover: {ex.Message}");
                }
            }

            if (!Prefer(manager, handle, chosen, notes, name))
            {
                continue;
            }

            applied++;
            faces.Add(new ConstrainedFace(name, TargetFace(chosen), gap));
        }

        return (applied, notes, faces);
    }

    /// <summary>
    /// Turns on the ribbon's Varying Rebar Set for this set. Only does anything once the
    /// handles are constrained, which is why it runs after <see cref="ConstrainToCover"/>.
    /// </summary>
    public static (bool Applied, string Note) SetVarying(Rebar rebar, bool varying = true)
    {
        ArgumentNullException.ThrowIfNull(rebar);
        try
        {
            rebar.GetShapeDrivenAccessor().UseRebarConstraintsToProduceVaryingBars = varying;
            return (true, string.Empty);
        }
        catch (RevitException ex)
        {
            return (false, $"could not set varying bars: {ex.Message}");
        }
    }

    /// <summary>
    /// How long a distribution Revit actually made, in mm, or null. Read back after
    /// constraining, because a set told to fill between two constrained ends decides its own
    /// length, and a run should report what happened rather than what it intended.
    /// </summary>
    public static double? ArrayLengthMm(Rebar? rebar)
    {
        if (rebar is null || !rebar.IsRebarShapeDriven())
        {
            return null;
        }

        try
        {
            return Length.FeetToMm(rebar.GetShapeDrivenAccessor().ArrayLength);
        }
        catch (RevitException ex)
        {
            FileLog.Info($"RC constraints: array length unavailable: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Constrains a run's worth of bars, optionally as varying sets.
    /// </summary>
    /// <returns>
    /// Handles applied; notes collapsed to one "Nx reason" line per distinct reason, sorted;
    /// and, for a varying set, one line per bar saying which cover face each end found
    /// ("label: StartOfBar→Top (+0 mm), ..."). The face lines are always reported, because
    /// "the varying set did not vary" and "it was tied to the wrong face" look identical in a model.
    /// </returns>
    public static (int Applied, IReadOnlyList<string> Notes, IReadOnlyList<string> Faces) ApplyToAll(
        IEnumerable<ElementId> rebarIds, Document document, Element host, bool varying = false, string label = "")
    {
        ArgumentNullException.ThrowIfNull(rebarIds);
        ArgumentNullException.ThrowIfNull(document);
        var applied = 0;
        var reasons = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var faceLines = new List<string>();
        foreach (var id in rebarIds)
        {
            if (document.GetElement(id) is not Rebar rebar)
            {
                continue;
            }

            var (count, found, faces) = ConstrainToCover(rebar, host);
            var notes = found.ToList();
            applied += count;
            if (varying)
            {
                if (count > 0)
                {
                    var (ok, note) = SetVarying(rebar);
                    if (!ok && note.Length > 0)
                    {
                        notes.Add(note);
                    }
                }

                var described = string.Join(", ", faces.Select(f => string.Create(CultureInfo.InvariantCulture,
                    $"{f.Handle}→{(f.Face.Length > 0 ? f.Face : "face")}{(f.GapMm is null ? string.Empty : $" ({f.GapMm.Value:+0;-0;+0} mm)")}")));
                var line = $"{(label.Length > 0 ? label : "varying set")}: {(described.Length > 0 ? described : "Revit offered no cover face to vary along")}";
                if (!faceLines.Contains(line))
                {
                    faceLines.Add(line);
                }
            }

            foreach (var note in notes)
            {
                reasons[note] = reasons.GetValueOrDefault(note) + 1;
            }
        }

        return (applied, reasons.Select(r => $"{r.Value}x {r.Key}").ToList(), faceLines);
    }

    /// <summary>A handle's type name, for example "StartOfBar".</summary>
    public static string HandleName(RebarConstrainedHandle handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        try
        {
            return handle.GetHandleType().ToString();
        }
        catch (RevitException)
        {
            return "?";
        }
    }

    private static (RebarConstraint? Constraint, double? GapMm) NearestCoverCandidate(IEnumerable<RebarConstraint> candidates)
    {
        RebarConstraint? best = null;
        double? bestGap = null;
        RebarConstraint? unranked = null;
        foreach (var candidate in candidates)
        {
            if (!candidate.IsToCover())
            {
                continue;
            }

            var gap = DistanceToCoverMm(candidate);
            if (gap is null)
            {
                unranked ??= candidate;
                continue;
            }

            if (bestGap is null || Math.Abs(gap.Value) < Math.Abs(bestGap.Value))
            {
                best = candidate;
                bestGap = gap;
            }
        }

        return best is not null ? (best, bestGap) : (unranked, null);
    }

    private static bool Prefer(RebarConstraintsManager manager, RebarConstrainedHandle handle, RebarConstraint constraint, List<string> notes, string name)
    {
        try
        {
#if REVIT2026_OR_GREATER
            _ = handle;
            manager.SetPreferredConstraint(constraint);
#else
            // Obsolete from 2025, but the handle-less call reported success and changed nothing
            // in a real 2025 run, so the handle form stays until that is re-checked.
#pragma warning disable CS0618
            manager.SetPreferredConstraintForHandle(handle, constraint);
#pragma warning restore CS0618
#endif
            return true;
        }
        catch (RevitException ex)
        {
            notes.Add($"{name}: {ex.Message}");
            return false;
        }
    }
}
