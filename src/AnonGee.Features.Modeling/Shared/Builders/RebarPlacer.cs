using System.Globalization;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.RcAutomation;
using LayoutRule = AnonGee.Core.RcAutomation.LayoutRule;
using AnonGee.Core.Structural;
using AnonGee.Core.Units;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using RevitException = Autodesk.Revit.Exceptions.ApplicationException;

namespace AnonGee.Features.Modeling.Shared.Builders;

/// <summary>What one placement attempt produced: the ids, and why anything is missing.</summary>
public sealed class PlacementResult
{
    /// <summary>The rebar elements created.</summary>
    public List<ElementId> Created { get; } = [];

    /// <summary>Why something was not placed (not an error).</summary>
    public List<string> Skipped { get; } = [];

    /// <summary>What failed.</summary>
    public List<string> Errors { get; } = [];

    /// <summary>Bars placed (a set of 12 counts 12).</summary>
    public int Bars { get; set; }

    /// <summary>Revit elements placed (a set of 12 counts 1).</summary>
    public int Elements { get; set; }

    /// <summary>Handles tied to the host's cover.</summary>
    public int Constrained { get; set; }

    /// <summary>What the constraint step could not do, one line per reason.</summary>
    public List<string> ConstraintNotes { get; } = [];

    /// <summary>Identity parameters that could not be written.</summary>
    public List<string> IdentityNotes { get; } = [];

    /// <summary>For varying sets: which cover face each end found.</summary>
    public List<string> ConstraintFaces { get; } = [];

    /// <summary>True when nothing failed.</summary>
    public bool Ok => Errors.Count == 0;

    /// <summary>Adds <paramref name="other"/> into this one; notes are kept once each.</summary>
    public PlacementResult Merge(PlacementResult other)
    {
        ArgumentNullException.ThrowIfNull(other);
        Created.AddRange(other.Created);
        Skipped.AddRange(other.Skipped);
        Errors.AddRange(other.Errors);
        Bars += other.Bars;
        Elements += other.Elements;
        Constrained += other.Constrained;
        AddOnce(ConstraintNotes, other.ConstraintNotes);
        AddOnce(IdentityNotes, other.IdentityNotes);
        AddOnce(ConstraintFaces, other.ConstraintFaces);
        return this;
    }

    internal static void AddOnce(List<string> target, IEnumerable<string> lines)
    {
        foreach (var line in lines)
        {
            if (!target.Contains(line))
            {
                target.Add(line);
            }
        }
    }
}

/// <summary>Which face of a host a cover applies to.</summary>
public enum CoverFace
{
    /// <summary>Top face.</summary>
    Top,

    /// <summary>Bottom face.</summary>
    Bottom,

    /// <summary>Every other face.</summary>
    Side,
}

/// <summary>
/// Places reinforcement and writes host cover. The writing half of the rebar builders.
/// </summary>
/// <remarks>
/// <para>Ported from <c>structural/rebar_factory.py</c>.</para>
/// <para><b>Never opens a transaction.</b> Every method assumes the caller's transaction:
/// a run places thousands of bars in chunks inside one transaction group, and a builder that
/// opened its own would nest them or hand the user a thousand undo steps.</para>
/// <para><b>A set is one element, and that is the whole performance story.</b> Thirty identical
/// bars placed with a layout rule are one element, and the schedule reads the same because
/// quantities come from the bar count. <see cref="RebarSpec"/> decides whether a run is uniform.</para>
/// <para>Failures come back as results, never exceptions: one bad bar in four hundred costs that
/// bar and a line in the report, not the run.</para>
/// </remarks>
public static class RebarPlacer
{
    /// <summary>The parameter a placed bar is stamped in.</summary>
    public const string StampParameter = "Comments";

    /// <summary>The stamp that says "this tool placed it", so a rerun can replace only its own bars.</summary>
    public const string StampText = "AnonGee RC Automation";

    /// <summary>
    /// A distribution Revit made more than this (mm) off what was asked for is reported.
    /// </summary>
    public const double ArrayLengthToleranceMm = 25.0;

    /// <summary>The cover type name used per face.</summary>
    public static string CoverTypeName(CoverFace face) => face switch
    {
        CoverFace.Top => "FOOTING TOP",
        CoverFace.Bottom => "FOOTING BOTTOM",
        CoverFace.Side => "FOOTING ALL SIDE",
        _ => "RC COVER",
    };

    /// <summary>
    /// A cover type for this face, matched by name and value or created once.
    /// </summary>
    /// <remarks>
    /// The cache is not an optimisation: a type created inside an open transaction is not seen by
    /// a fresh collector until the document regenerates, so without it each face would create
    /// another type. It is keyed by face as well as value, because keyed by value alone a
    /// schedule with 50 mm top and side cover put the type named FOOTING TOP on the sides too.
    /// Requires a transaction when it has to create.
    /// </remarks>
    public static (ElementId? Id, bool Created) EnsureCoverType(Document document, double? coverMm, CoverFace face, IDictionary<(CoverFace, long), ElementId> cache)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(cache);
        if (coverMm is not { } cover || cover == 0)
        {
            return (null, false);
        }

        var key = (face, (long)Math.Round(cover, MidpointRounding.ToEven));
        if (cache.TryGetValue(key, out var cached))
        {
            return (cached, false);
        }

        var wanted = CoverTypeName(face);
        if (RebarTypes.MatchCoverType(document, cover, nameHint: wanted) is { } existing)
        {
            cache[key] = existing;
            return (existing, false);
        }

        foreach (var name in new[] { wanted, $"{wanted} {ScheduleText.G(cover)}" })
        {
            try
            {
                var created = RebarCoverType.Create(document, name, Length.MmToFeet(cover));
                cache[key] = created.Id;
                return (created.Id, true);
            }
            catch (RevitException ex)
            {
                // Usually the name is taken by a type of another value; try the next name.
                FileLog.Info($"RC cover: could not create '{name}': {ex.Message}");
            }
        }

        var fallback = RebarTypes.MatchCoverType(document, cover);
        if (fallback is not null)
        {
            cache[key] = fallback;
        }

        return (fallback, false);
    }

    /// <summary>Which cover parameters this host has, and whether they are read-only. A probe diagnostic.</summary>
    public static string DescribeCover(Element host)
    {
        ArgumentNullException.ThrowIfNull(host);
        var lines = new List<string>();
        foreach (var face in new[] { CoverFace.Bottom, CoverFace.Side, CoverFace.Top })
        {
            var found = CoverParameters(face).Select(b => (b, p: host.get_Parameter(b))).FirstOrDefault(x => x.p is not null);
            lines.Add(found.p is null
                ? $"  {Face(face)}: no parameter"
                : $"  {Face(face)}: {found.b}{(found.p.IsReadOnly ? " (read-only)" : string.Empty)}");
        }

        return string.Join("\n", lines);
    }

    /// <summary>
    /// Writes the scheduled cover onto the element itself, so the model carries the number and
    /// constrained bars have something real to follow. Requires a transaction.
    /// </summary>
    /// <returns>Applied lines ("top → FOOTING TOP (50 mm)"), created type lines, and notes.</returns>
    public static (IReadOnlyList<string> Applied, IReadOnlyList<string> Created, IReadOnlyList<string> Notes) SetHostCover(
        Document document, Element host, double? topMm, double? bottomMm, double? sideMm, IDictionary<(CoverFace, long), ElementId> cache)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(host);
        var applied = new List<string>();
        var created = new List<string>();
        var notes = new List<string>();
        ElementId? lastId = null;
        foreach (var (face, value) in new[] { (CoverFace.Top, topMm), (CoverFace.Bottom, bottomMm), (CoverFace.Side, sideMm) })
        {
            if (value is not { } mm || mm == 0)
            {
                continue;
            }

            var (coverId, wasCreated) = EnsureCoverType(document, mm, face, cache);
            if (coverId is null)
            {
                notes.Add($"no cover type for {ScheduleText.G(mm)} mm ({Face(face)})");
                continue;
            }

            var name = document.GetElement(coverId)?.Name is { Length: > 0 } n ? n : CoverTypeName(face);
            if (wasCreated)
            {
                created.Add($"{name} ({ScheduleText.G(mm)} mm)");
            }

            var (ok, note) = SetCoverParameter(host, face, coverId);
            if (ok)
            {
                applied.Add($"{Face(face)} → {name} ({ScheduleText.G(mm)} mm)");
            }
            else
            {
                notes.Add(note.Length > 0 ? note : $"{Face(face)} cover could not be applied");
                lastId = coverId;
            }
        }

        if (applied.Count == 0 && sideMm is > 0 or < 0 && SetCommonCover(document, host, lastId))
        {
            applied.Add("all faces (common cover)");
            notes.Add("faces could not be set individually; one common cover was applied instead");
        }

        return (applied, created, notes);
    }

    /// <summary>All faces at once, for a host that will not take them one by one.</summary>
    public static bool SetCommonCover(Document document, Element host, ElementId? coverId)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (coverId is null || document.GetElement(coverId) is not RebarCoverType cover || RebarHostData.GetRebarHostData(host) is not { } data)
        {
            return false;
        }

        try
        {
            data.SetCommonCoverType(cover);
            return true;
        }
        catch (RevitException ex)
        {
            FileLog.Info($"RC cover: common cover refused: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// One <see cref="Rebar"/> from one bar spec. Shape-driven, both ends unhooked, reusing a
    /// matching shape and adding one when none matches. Stamped and made unobscured in
    /// <paramref name="view"/>. Requires a transaction; throws on failure (callers report it).
    /// </summary>
    public static (Rebar Rebar, int SkippedSegments) CreateBar(
        Document document, Element host, BarSpec bar, ElementId barTypeId, XYZ? originFeet = null, double rotationDegrees = 0.0,
        View? view = null, Point3? arrayVector = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(bar);
        var (curves, skipped) = RebarGeometry.LineCurves(bar, originFeet, rotationDegrees);
        if (curves.Count == 0)
        {
            throw new InvalidOperationException("bar has no usable segments");
        }

        if (document.GetElement(barTypeId) is not RebarBarType barType)
        {
            throw new InvalidOperationException("bar type could not be resolved");
        }

        var normal = RebarGeometry.NormalFor(arrayVector, rotationDegrees);
        var style = bar.Role == BarRole.ColumnTie ? RebarStyle.StirrupTie : RebarStyle.Standard;
#if REVIT2026_OR_GREATER
        // 2027 removed the hook-type overload; BarTerminationsData with no hooks is the same bar.
        var rebar = Rebar.CreateFromCurves(document, style, barType, host, normal, curves, new BarTerminationsData(document), true, true);
#else
        var rebar = Rebar.CreateFromCurves(document, style, barType, null, null, host, normal, curves,
            RebarHookOrientation.Right, RebarHookOrientation.Right, true, true);
#endif
        Stamp(rebar);
        ShowInView(rebar, view);
        return (rebar, skipped);
    }

    /// <summary>
    /// Turns one placed bar into the whole run using the schedule's own rule. Revit distributes
    /// along the normal given to <c>CreateFromCurves</c>, which is why that is the array vector.
    /// </summary>
    /// <returns>False when the set has neither spacing nor length, and the single bar is left.</returns>
    public static bool ApplyLayout(Rebar rebar, BarSetSpec barSet)
    {
        ArgumentNullException.ThrowIfNull(rebar);
        ArgumentNullException.ThrowIfNull(barSet);
        var accessor = rebar.GetShapeDrivenAccessor();
        var count = Math.Max(1, barSet.Count);
        var spacing = Length.MmToFeet(barSet.SpacingMm ?? 0.0);
        var length = Length.MmToFeet(barSet.ArrayLengthMm ?? 0.0);
        if (barSet.LayoutRule == LayoutRule.NumberWithSpacing && spacing > 0)
        {
            accessor.SetLayoutAsNumberWithSpacing(count, spacing, true, true, true);
        }
        else if (barSet.LayoutRule == LayoutRule.MaximumSpacing && spacing > 0 && length > 0)
        {
            accessor.SetLayoutAsMaximumSpacing(spacing, length, true, true, true);
        }
        else if (length > 0)
        {
            accessor.SetLayoutAsFixedNumber(count, length, true, true, true);
        }
        else
        {
            return false;
        }

        return true;
    }

    /// <summary>
    /// One scheduled footing layer, as a single set. A uniform run carries its own layout; a
    /// varying run (a non-rectangular pad) is a varying set tied to the host's cover.
    /// Identity fields come from <paramref name="hostIdentity"/> when given. Requires a transaction.
    /// </summary>
    public static PlacementResult PlaceLayer(
        Document document, Element host, LayerPlan plan, ElementId barTypeId, XYZ? originFeet = null, double rotationDegrees = 0.0,
        View? view = null, bool constrain = true, IReadOnlyDictionary<string, string>? hostIdentity = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(plan);
        var result = new PlacementResult();
        if (plan.AsSet() is not { } barSet)
        {
            result.Skipped.Add($"nothing to place: {(plan.Notes.Count > 0 ? string.Join("; ", plan.Notes) : "no bar positions")}");
            return result;
        }

        try
        {
            var (rebar, _) = CreateBar(document, host, barSet.Bar, barTypeId, originFeet, rotationDegrees, view, barSet.ArrayVector);
            ApplyLayout(rebar, barSet);
            if (hostIdentity is { Count: > 0 })
            {
                var values = IdentityFields.RebarValues(hostIdentity, plan.Row.Layer, plan.Row.Direction, plan.Row.SpacingMm,
                    document.GetElement(barTypeId)?.Name ?? string.Empty, barSet.Count, host.Category?.Name ?? string.Empty);
                PlacementResult.AddOnce(result.IdentityNotes, IdentityParameters.Write(rebar, values).Notes);
            }

            result.Created.Add(rebar.Id);
            result.Elements++;
            result.Bars += barSet.Count;
        }
        catch (Exception ex) when (ex is RevitException or InvalidOperationException)
        {
            result.Errors.Add($"{barSet.Bar.Label}: {ex.Message}");
            return result;
        }

        if (constrain)
        {
            Constrain(document, host, result, barSet.Varying, barSet.Bar.Label);
        }

        var actual = RebarConstraints.ArrayLengthMm(document.GetElement(result.Created[0]) as Rebar);
        if (actual is { } made && barSet.ArrayLengthMm is { } asked && asked != 0 && Math.Abs(made - asked) > ArrayLengthToleranceMm)
        {
            result.ConstraintNotes.Add(string.Create(CultureInfo.InvariantCulture,
                $"{barSet.Bar.Label}: asked for a {asked:0} mm distribution, Revit made it {made:0} mm"));
        }

        return result;
    }

    /// <summary>One bar set (what column ties come through as). Requires a transaction.</summary>
    public static PlacementResult PlaceSet(Document document, Element host, BarSetSpec barSet, ElementId barTypeId, XYZ? originFeet = null, double rotationDegrees = 0.0, View? view = null)
    {
        ArgumentNullException.ThrowIfNull(barSet);
        var result = new PlacementResult();
        try
        {
            var (rebar, _) = CreateBar(document, host, barSet.Bar, barTypeId, originFeet, rotationDegrees, view, barSet.ArrayVector);
            ApplyLayout(rebar, barSet);
            result.Created.Add(rebar.Id);
            result.Elements++;
            result.Bars += Math.Max(1, barSet.Count);
        }
        catch (Exception ex) when (ex is RevitException or InvalidOperationException)
        {
            result.Errors.Add($"{barSet.Bar.Label}: {ex.Message}");
        }

        return result;
    }

    /// <summary>Individual bars (what column main bars come through as). Requires a transaction.</summary>
    public static PlacementResult PlaceBars(Document document, Element host, IEnumerable<BarSpec> bars, ElementId barTypeId, XYZ? originFeet = null, double rotationDegrees = 0.0, View? view = null, Point3? arrayVector = null)
    {
        ArgumentNullException.ThrowIfNull(bars);
        var result = new PlacementResult();
        foreach (var bar in bars)
        {
            try
            {
                var (rebar, _) = CreateBar(document, host, bar, barTypeId, originFeet, rotationDegrees, view, arrayVector);
                result.Created.Add(rebar.Id);
                result.Elements++;
                result.Bars++;
            }
            catch (Exception ex) when (ex is RevitException or InvalidOperationException)
            {
                result.Errors.Add($"{bar.Label}: {ex.Message}");
            }
        }

        return result;
    }

    /// <summary>Ids of bars in <paramref name="host"/> that this tool placed (stamped). Anything else was placed by a person.</summary>
    public static IReadOnlyList<ElementId> ExistingStampedRebar(Element host)
    {
        if (host is null || RebarHostData.GetRebarHostData(host) is not { } data)
        {
            return [];
        }

        return data.GetRebarsInHost()
            .Where(r => r.LookupParameter(StampParameter) is { HasValue: true } p && (p.AsString() ?? string.Empty) == StampText)
            .Select(r => r.Id)
            .ToList();
    }

    /// <summary>
    /// Makes the bar read through the concrete in <paramref name="view"/> (unobscured), the way
    /// a detailer expects. Revit stores this per view. "View as solid" has no API from 2025 on.
    /// </summary>
    public static bool ShowInView(Rebar rebar, View? view)
    {
        ArgumentNullException.ThrowIfNull(rebar);
        if (view is null)
        {
            return false;
        }

        try
        {
            rebar.SetUnobscuredInView(view, true);
            return true;
        }
        catch (RevitException ex)
        {
            FileLog.Info($"RC rebar: could not show bar unobscured in '{view.Name}': {ex.Message}");
            return false;
        }
    }

    private static void Constrain(Document document, Element host, PlacementResult result, bool varying, string label)
    {
        // A bar created a moment ago has no handles to offer candidates for until Revit has caught up.
        document.Regenerate();
        var (applied, notes, faces) = RebarConstraints.ApplyToAll(result.Created, document, host, varying, label);
        result.Constrained += applied;
        PlacementResult.AddOnce(result.ConstraintNotes, notes);
        PlacementResult.AddOnce(result.ConstraintFaces, faces);
    }

    private static void Stamp(Rebar rebar)
    {
        var parameter = rebar.LookupParameter(StampParameter);
        if (parameter is { IsReadOnly: false, StorageType: StorageType.String })
        {
            parameter.Set(StampText);
        }
    }

    private static (bool Ok, string Note) SetCoverParameter(Element host, CoverFace face, ElementId coverId)
    {
        foreach (var builtIn in CoverParameters(face))
        {
            var parameter = host.get_Parameter(builtIn);
            if (parameter is null)
            {
                continue;
            }

            if (parameter.IsReadOnly)
            {
                return (false, $"{Face(face)}: the host's {builtIn} parameter is read-only");
            }

            try
            {
                return parameter.Set(coverId) ? (true, string.Empty) : (false, $"{Face(face)}: Revit refused the cover type");
            }
            catch (RevitException ex)
            {
                return (false, $"{Face(face)}: {ex.Message}");
            }
        }

        return (false, $"{Face(face)}: the host has no cover parameter for this face");
    }

    private static BuiltInParameter[] CoverParameters(CoverFace face) => face switch
    {
        CoverFace.Top => [BuiltInParameter.CLEAR_COVER_TOP, BuiltInParameter.CLEAR_COVER],
        CoverFace.Bottom => [BuiltInParameter.CLEAR_COVER_BOTTOM, BuiltInParameter.CLEAR_COVER],
        _ => [BuiltInParameter.CLEAR_COVER_OTHER, BuiltInParameter.CLEAR_COVER],
    };

    private static string Face(CoverFace face) => face.ToString().ToLowerInvariant();
}
