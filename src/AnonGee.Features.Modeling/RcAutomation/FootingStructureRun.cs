using AnonGee.Core.Geometry2D;
using AnonGee.Core.RcAutomation;
using AnonGee.Core.Structural;
using AnonGee.Core.Text;
using AnonGee.Features.Modeling.Shared.Builders;
using Autodesk.Revit.DB;

namespace AnonGee.Features.Modeling.RcAutomation;

/// <summary>One pad to build: where it goes, what shape, and whether it can be built. Revit-side only.</summary>
public sealed class FootingPlan
{
    /// <summary>Creates a plan for one scheduled pad.</summary>
    public FootingPlan(FootingPlacement placement)
    {
        ArgumentNullException.ThrowIfNull(placement);
        Mark = placement.Mark;
        TypeMark = placement.TypeMark;
        LevelName = placement.Level;
        RotationDegrees = placement.RotationDegrees ?? 0.0;
        OffsetMm = placement.TopOffsetMm ?? 0.0;
    }

    /// <summary>The pad's mark.</summary>
    public string Mark { get; }

    /// <summary>Its schedule type.</summary>
    public string TypeMark { get; }

    /// <summary>A <see cref="HostStatus"/> value (Create, Exists or Invalid).</summary>
    public string Status { get; set; } = HostStatus.Create;

    /// <summary>Why, when not plain Create.</summary>
    public string Reason { get; set; } = string.Empty;

    /// <summary>Plan position (grid crossing or coordinates), mm.</summary>
    public Point2? PositionMm { get; set; }

    /// <summary>Outline relative to the position, mm.</summary>
    public IReadOnlyList<Point2>? OutlineMm { get; set; }

    /// <summary>The level it sits on.</summary>
    public ElementId? LevelId { get; set; }

    /// <summary>The model's name for that level (the schedule's until resolved).</summary>
    public string LevelName { get; set; }

    /// <summary>Thickness, mm.</summary>
    public double? ThicknessMm { get; set; }

    /// <summary>Rotation about its position, degrees.</summary>
    public double RotationDegrees { get; }

    /// <summary>Top offset from the level, mm.</summary>
    public double OffsetMm { get; }

    /// <summary>Top cover, mm.</summary>
    public double? CoverTopMm { get; set; }

    /// <summary>Bottom cover, mm.</summary>
    public double? CoverBottomMm { get; set; }

    /// <summary>Side cover, mm.</summary>
    public double? CoverSideMm { get; set; }

    /// <summary>Identity fields for the pad.</summary>
    public Dictionary<string, string> Identity { get; } = new(StringComparer.Ordinal);

    /// <summary>True when it will be built.</summary>
    public bool WillCreate => Status == HostStatus.Create;
}

/// <summary>
/// Builds the footings a schedule describes ("Create structure and reinforcement", phase 1).
/// </summary>
/// <remarks>
/// <para>Ported from <c>structural/structure_run.py</c> (0.2.0). A pad's shape, position and level
/// each come from somewhere different, and any one missing means it cannot be built. So the whole
/// lot is resolved first, for every row, and reported together: a run that stops at the twelfth
/// footing because it names an unmapped level is the outcome this avoids.</para>
/// <para><see cref="Plan"/> reads; <see cref="CreateOne"/> writes inside the caller's transaction.</para>
/// </remarks>
public static class FootingStructureRun
{
    /// <summary>Marks already on a foundation, so a second run does not duplicate them.</summary>
    public static IReadOnlySet<string> ExistingMarks(Document document, string keyParameter = RebarHosts.DefaultKeyParameter) =>
        RebarHosts.ElementsIn(document, RebarHosts.FootingCategory)
            .Select(e => RebarHosts.ParameterText(e, keyParameter).Trim())
            .Where(v => v.Length > 0)
            .ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// Every scheduled pad, resolved, plus notes and blockers. Blockers are wrong with the run as
    /// a whole (no floor type, an unmatched level); they are kept apart because one stops
    /// everything and a hundred row problems do not. Reads only.
    /// </summary>
    public static (IReadOnlyList<FootingPlan> Plans, IReadOnlyList<string> Notes, IReadOnlyList<string> Blockers) Plan(
        Document document, WorkbookData workbook, string keyParameter = RebarHosts.DefaultKeyParameter)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(workbook);
        var notes = new List<string>();
        var blockers = new List<string>();
        var types = FootingBuilder.FoundationTypes(document);
        if (types.Count == 0)
        {
            blockers.Add("This project has no floor types at all, so there is nothing to make a foundation from. Load a Structural Foundation floor type.");
        }
        else if (!types[0].IsFoundation)
        {
            notes.Add("No Structural Foundation floor type is loaded — pads will be created as ordinary floors and filed under Floors.");
        }

        var (levelIds, levelNotes, levelMissing) = ModelDatum.BuildLevelMap(document, workbook.FootingPlacements.Select(p => p.Level), workbook.LevelMap);
        notes.AddRange(levelNotes);
        if (levelMissing.Count > 0)
        {
            var available = ModelDatum.Levels(document).Select(l => l.Name);
            blockers.Add($"These level names could not be matched: {string.Join("; ", levelMissing)}. The model has: {string.Join(", ", available)}. "
                + "Add a LEVELS sheet to the workbook — two columns, the name the schedule uses and the name this model uses — or rename the level.");
        }

        var grids = ModelDatum.Grids(document);
        var already = ExistingMarks(document, keyParameter);
        var plans = new List<FootingPlan>();
        foreach (var placement in workbook.FootingPlacements)
        {
            var item = PlanOne(workbook, placement, levelIds, grids, already);
            item.LevelName = (item.LevelId is not null ? document.GetElement(item.LevelId)?.Name : null) is { Length: > 0 } name ? name : placement.Level;
            if (item.Identity.Count > 0)
            {
                item.Identity[IdentityFields.LevelV] = item.LevelName;
            }

            plans.Add(item);
        }

        return (plans, notes, blockers);
    }

    /// <summary>
    /// Places one pad with its per-thickness type, cover and identity fields. Requires a
    /// transaction. Throws only when the pad cannot exist; anything else is a note.
    /// </summary>
    public static (Floor Element, IReadOnlyList<string> Notes) CreateOne(
        Document document, FootingPlan item, ElementId baseTypeId, IDictionary<long, FloorType> typeCache,
        IDictionary<(CoverFace, long), ElementId> coverCache, bool writeIdentity)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(item);
        var notes = new List<string>();
        var (floorType, note) = FootingBuilder.ResolveType(document, baseTypeId, item.ThicknessMm, typeCache);
        if (floorType is null)
        {
            throw new InvalidOperationException(note ?? "no floor type");
        }

        if (!string.IsNullOrEmpty(note))
        {
            notes.Add(note);
        }

        var (floor, skipped) = FootingBuilder.Create(document, item.OutlineMm ?? [], floorType.Id, item.LevelId!,
            item.PositionMm ?? default, item.RotationDegrees, item.OffsetMm, item.Mark);
        if (skipped > 0)
        {
            notes.Add($"{Plural.Of(skipped, "repeated outline point")} were dropped");
        }

        var (applied, created, coverNotes) = RebarPlacer.SetHostCover(document, floor, item.CoverTopMm, item.CoverBottomMm, item.CoverSideMm, coverCache);
        notes.AddRange(created.Select(c => $"created cover type {c}"));
        if (applied.Count > 0)
        {
            notes.Add($"cover: {string.Join("; ", applied)}");
        }
        else if (item.CoverTopMm is > 0 or < 0 || item.CoverBottomMm is > 0 or < 0)
        {
            notes.Add($"{item.Mark}: no cover could be written onto the element");
        }

        notes.AddRange(coverNotes);
        if (writeIdentity && item.Identity.Count > 0)
        {
            var (written, parameterNotes) = IdentityParameters.Write(floor, item.Identity);
            if (written.Count > 0)
            {
                notes.Add($"identity: {string.Join(", ", written.Select(n => $"{n}={item.Identity[n]}"))}");
            }

            notes.AddRange(parameterNotes.Select(n => $"identity {n}"));
        }

        return (floor, notes);
    }

    /// <summary>
    /// Reinforces a pad this run just made, in the pad's own frame: bars planned from the outline
    /// the pad was built from and placed at the point it was placed at, turned by the same angle.
    /// Planning from the type's rectangle against the bounding-box centre instead put the bars
    /// 2.25 m outside the concrete on a non-rectangular pad, whose outline runs from the placement
    /// point rather than around it. Only the height is read off the element. Requires a transaction.
    /// </summary>
    public static PlacementResult ReinforceNew(
        Document document, WorkbookData workbook, FootingPlan item, ElementId elementId,
        IReadOnlyDictionary<(double?, string), ElementId> barTypeIds, View? view, bool writeIdentity)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(workbook);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(barTypeIds);
        var result = new PlacementResult();
        if (document.GetElement(elementId) is not { } element)
        {
            result.Errors.Add($"{item.Mark}: the pad vanished");
            return result;
        }

        if (!RebarHosts.IsValidHost(element))
        {
            result.Skipped.Add($"{item.Mark}: {RebarHosts.WhyNotAHost(element)}");
            return result;
        }

        var footing = workbook.FootingType(item.TypeMark);
        var rows = workbook.FootingRebarFor(item.TypeMark);
        if (footing is null || rows.Count == 0)
        {
            result.Skipped.Add($"{item.Mark}: nothing scheduled to reinforce it with");
            return result;
        }

        if (RebarHosts.BottomElevationMm(element) is not { } bottom)
        {
            result.Errors.Add($"{item.Mark}: could not measure the new pad");
            return result;
        }

        var position = item.PositionMm ?? default;
        var origin = RebarGeometry.OriginXyz(position.X, position.Y, bottom);
        foreach (var layer in RebarSpec.PlanFooting(footing, rows, outline: item.OutlineMm))
        {
            if (!barTypeIds.TryGetValue(FootingRebarRun.BarKey(layer.Row), out var barTypeId))
            {
                result.Skipped.Add($"{item.Mark} {layer.Row.Layer}: no bar type for {ScheduleText.G(layer.Row.DiameterMm)} mm");
                continue;
            }

            result.Merge(RebarPlacer.PlaceLayer(document, element, layer, barTypeId, origin, item.RotationDegrees, view,
                hostIdentity: writeIdentity ? item.Identity : null));
        }

        return result;
    }

    private static FootingPlan PlanOne(WorkbookData workbook, FootingPlacement placement, IReadOnlyDictionary<string, ElementId> levelIds, IReadOnlyDictionary<string, Grid> grids, IReadOnlySet<string> already)
    {
        var footing = workbook.FootingType(placement.TypeMark);
        var item = new FootingPlan(placement);
        if (footing is null)
        {
            item.Status = HostStatus.Invalid;
            item.Reason = $"no footing type '{placement.TypeMark}' in the workbook";
            return item;
        }

        if (already.Contains(placement.Mark))
        {
            item.Status = HostStatus.Exists;
            item.Reason = "a foundation already carries this mark — it is left alone rather than duplicated";
            return item;
        }

        item.LevelId = levelIds.GetValueOrDefault(placement.Level);
        if (item.LevelId is null)
        {
            item.Status = HostStatus.Invalid;
            item.Reason = $"level '{placement.Level}' could not be matched";
            return item;
        }

        var (position, note) = PositionMm(placement, grids);
        if (position is null)
        {
            item.Status = HostStatus.Invalid;
            item.Reason = note ?? string.Empty;
            return item;
        }

        item.PositionMm = position;
        item.OutlineMm = RebarSpec.OutlineFor(footing, placement);
        foreach (var pair in IdentityFields.FromPlacement(placement, footing, placement.Level, item.OutlineMm))
        {
            item.Identity[pair.Key] = pair.Value;
        }

        item.ThicknessMm = footing.ThicknessMm;
        item.CoverTopMm = footing.CoverTopMm;
        item.CoverBottomMm = footing.CoverBottomMm;
        item.CoverSideMm = footing.CoverSideMm;
        if (item.ThicknessMm is null or 0)
        {
            item.Status = HostStatus.Invalid;
            item.Reason = "the footing type has no thickness";
        }

        return item;
    }

    private static (Point2? Position, string? Note) PositionMm(FootingPlacement placement, IReadOnlyDictionary<string, Grid> grids)
    {
        Point2? coordinates = placement.HasCoordinates ? new Point2(placement.XMm!.Value, placement.YMm!.Value) : null;
        if (placement.HasGridReference)
        {
            var (point, note) = ModelDatum.IntersectionMm(grids, placement.GridX, placement.GridY);
            return point is not null ? (point, null) : coordinates is not null ? (coordinates, null) : (null, note);
        }

        return coordinates is not null ? (coordinates, null) : (null, "no grid reference and no coordinates");
    }
}
