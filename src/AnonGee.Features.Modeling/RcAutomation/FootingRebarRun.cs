using System.Globalization;
using AnonGee.Core.RcAutomation;
using AnonGee.Core.Structural;
using AnonGee.Core.Units;
using AnonGee.Features.Modeling.Shared.Builders;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using RevitException = Autodesk.Revit.Exceptions.ApplicationException;

namespace AnonGee.Features.Modeling.RcAutomation;

/// <summary>One existing footing, what it would get, and whether it is going to get it. Revit-side only.</summary>
public sealed class HostPlan
{
    /// <summary>Creates a plan for one host.</summary>
    public HostPlan(string key, string typeMark, ElementId elementId, string level)
    {
        Key = key;
        TypeMark = typeMark;
        ElementId = elementId;
        Level = level;
    }

    /// <summary>The key read off the element (its Mark).</summary>
    public string Key { get; }

    /// <summary>The schedule type it belongs to.</summary>
    public string TypeMark { get; }

    /// <summary>The footing.</summary>
    public ElementId ElementId { get; }

    /// <summary>Its level name.</summary>
    public string Level { get; }

    /// <summary>A <see cref="HostStatus"/> value.</summary>
    public string Status { get; set; } = HostStatus.Create;

    /// <summary>Why, when not plain Create.</summary>
    public string Reason { get; set; } = string.Empty;

    /// <summary>The layers it would get.</summary>
    public IReadOnlyList<LayerPlan> Layers { get; set; } = [];

    /// <summary>Identity fields for the host, which its bars copy.</summary>
    public IReadOnlyDictionary<string, string> Identity { get; set; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Bars it would get.</summary>
    public int Bars => Layers.Sum(l => l.Count);

    /// <summary>Elements those bars would be.</summary>
    public int Elements => Layers.Sum(l => l.ElementCount);

    /// <summary>True when it will be reinforced.</summary>
    public bool WillCreate => Status == HostStatus.Create;

    /// <summary>As a window row.</summary>
    public RcPlanRow ToRow() => new(Key, TypeMark, "Footing", Status, Reason, Bars, Elements, Level);
}

/// <summary>
/// Reinforces footings that already exist ("Reinforce existing structure"). Plans before any
/// transaction, so the window can show what is about to happen.
/// </summary>
/// <remarks>
/// <para>Ported from <c>structural/rebar_run.py</c>. Three judgements:</para>
/// <para>A host that cannot take reinforcement is skipped, not attempted.</para>
/// <para>A pad not the size it was scheduled is skipped too: bars are planned from the schedule
/// and placed against the host's bounding box, and where those disagree (a different type, or a
/// rotation that makes the box bigger than the pad) the bars would not fit the concrete.</para>
/// <para>Nothing goes into a host that already has bars, unless the user asked to replace what
/// this tool placed before: re-running a workbook must not double the steel.</para>
/// </remarks>
public static class FootingRebarRun
{
    /// <summary>How far (mm) a modelled pad may differ from the schedule and still be reinforced.</summary>
    public const double SizeToleranceMm = 25.0;

    /// <summary>What each existing footing would get. Reads only.</summary>
    public static IReadOnlyList<HostPlan> PlanFootings(Document document, WorkbookData workbook, string keyParameter = RebarHosts.DefaultKeyParameter, bool replace = false)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(workbook);
        var placementByMark = new Dictionary<string, FootingPlacement>(StringComparer.Ordinal);
        foreach (var placement in workbook.FootingPlacements.Where(p => p.Mark.Length > 0))
        {
            placementByMark[placement.Mark] = placement;
        }

        var index = RebarHosts.IndexByKey(document, RebarHosts.FootingCategory, keyParameter);
        var plans = new List<HostPlan>();
        foreach (var key in index.Keys.Order(StringComparer.Ordinal))
        {
            foreach (var element in index[key])
            {
                plans.Add(PlanOne(workbook, key, element, placementByMark, replace));
            }
        }

        return plans;
    }

    /// <summary>
    /// Every scheduled (diameter, bar type name) resolved to a bar type once for the run, plus
    /// the ones the model cannot supply.
    /// </summary>
    public static (IReadOnlyDictionary<(double?, string), ElementId> Resolved, IReadOnlyList<(double? DiameterMm, string Name)> Missing) ResolveBarTypes(Document document, WorkbookData workbook)
    {
        ArgumentNullException.ThrowIfNull(workbook);
        var types = RebarTypes.BarTypes(document);
        var resolved = new Dictionary<(double?, string), ElementId>();
        var missing = new List<(double?, string)>();
        foreach (var row in workbook.FootingRebar.Cast<RebarRow>().Concat(workbook.ColumnRebar))
        {
            var key = BarKey(row);
            if (resolved.ContainsKey(key) || missing.Contains(key))
            {
                continue;
            }

            if (TypeMatcher.MatchBar(types, row.DiameterMm, row.BarType) is { } found)
            {
                resolved[key] = new ElementId(found.Id);
            }
            else
            {
                missing.Add(key);
            }
        }

        return (resolved, missing);
    }

    /// <summary>The key a row's bar type is resolved under.</summary>
    public static (double?, string) BarKey(RebarRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return (row.DiameterMm, (row.BarType ?? string.Empty).Trim());
    }

    /// <summary>
    /// Places one footing's reinforcement against its bounding-box centre and bottom. With
    /// <paramref name="replace"/>, bars this tool placed before are deleted first. Requires a transaction.
    /// </summary>
    public static PlacementResult PlaceFooting(Document document, HostPlan plan, IReadOnlyDictionary<(double?, string), ElementId> barTypeIds, View? view, bool replace, bool writeIdentity)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(barTypeIds);
        var result = new PlacementResult();
        if (document.GetElement(plan.ElementId) is not { } element)
        {
            result.Errors.Add($"{plan.Key}: the element is gone");
            return result;
        }

        if (replace)
        {
            foreach (var id in RebarPlacer.ExistingStampedRebar(element))
            {
                try
                {
                    document.Delete(id);
                }
                catch (RevitException ex)
                {
                    result.Errors.Add($"{plan.Key}: could not remove an earlier bar: {ex.Message}");
                }
            }
        }

        if (RebarHosts.PlanOriginMm(element) is not { } centre || RebarHosts.BottomElevationMm(element) is not { } bottom)
        {
            result.Errors.Add($"{plan.Key}: could not measure the element");
            return result;
        }

        var origin = RebarGeometry.OriginXyz(centre.X, centre.Y, bottom);
        foreach (var layer in plan.Layers)
        {
            if (!barTypeIds.TryGetValue(BarKey(layer.Row), out var barTypeId))
            {
                result.Skipped.Add($"{plan.Key} {layer.Row.Layer}: no bar type for {ScheduleText.G(layer.Row.DiameterMm)} mm");
                continue;
            }

            result.Merge(RebarPlacer.PlaceLayer(document, element, layer, barTypeId, origin, 0.0, view,
                hostIdentity: writeIdentity ? plan.Identity : null));
        }

        return result;
    }

    private static HostPlan PlanOne(WorkbookData workbook, string key, Element element, IReadOnlyDictionary<string, FootingPlacement> placementByMark, bool replace)
    {
        // The key is a placement mark when the workbook carries placement, and the type mark
        // itself otherwise: one rule covers projects keyed off Mark and off Type Mark alike.
        var placement = placementByMark.GetValueOrDefault(key);
        var typeMark = placement?.TypeMark ?? key;
        var plan = new HostPlan(key, typeMark, element.Id, RebarHosts.LevelName(element));
        var footing = workbook.FootingType(typeMark);
        plan.Identity = IdentityFields.HostValues(key, typeMark, plan.Level,
            IdentityFields.FootingItem(footing, placement?.Outline), placement?.GridX ?? string.Empty, placement?.GridY ?? string.Empty);
        if (footing is null)
        {
            plan.Status = HostStatus.Skip;
            plan.Reason = $"no footing type '{typeMark}' in the workbook";
            return plan;
        }

        var rows = workbook.FootingRebarFor(typeMark);
        if (rows.Count == 0)
        {
            plan.Status = HostStatus.Skip;
            plan.Reason = $"no reinforcement scheduled for {typeMark}";
            return plan;
        }

        if (!RebarHosts.IsValidHost(element))
        {
            plan.Status = HostStatus.Invalid;
            plan.Reason = RebarHosts.WhyNotAHost(element) ?? string.Empty;
            return plan;
        }

        var (length, width) = RebarSpec.ScheduledExtentMm(footing, placement);
        var (sized, note) = SizedAsScheduled(element, length, width);
        if (!sized)
        {
            plan.Status = HostStatus.Invalid;
            plan.Reason = note;
            return plan;
        }

        var stamped = RebarPlacer.ExistingStampedRebar(element);
        if (HasAnyRebar(element) && !(replace && stamped.Count > 0))
        {
            plan.Status = HostStatus.HasRebar;
            plan.Reason = "this footing already carries reinforcement; tick Replace to rebuild what this tool placed";
            return plan;
        }

        plan.Layers = RebarSpec.PlanFooting(footing, rows, placement);
        if (plan.Bars == 0)
        {
            plan.Status = HostStatus.Skip;
            var notes = string.Join("; ", plan.Layers.SelectMany(l => l.Notes));
            plan.Reason = notes.Length > 0 ? notes : "no bars fell inside the pad";
        }

        return plan;
    }

    private static (bool Ok, string Note) SizedAsScheduled(Element element, double? lengthMm, double? widthMm)
    {
        if (lengthMm is not { } length || length == 0 || widthMm is not { } width || width == 0 || element.get_BoundingBox(null) is not { } box)
        {
            return (true, string.Empty);
        }

        var measured = new[] { Length.FeetToMm(box.Max.X - box.Min.X), Length.FeetToMm(box.Max.Y - box.Min.Y) }.Order().ToArray();
        var scheduled = new[] { length, width }.Order().ToArray();
        for (var i = 0; i < 2; i++)
        {
            if (Math.Abs(measured[i] - scheduled[i]) > SizeToleranceMm)
            {
                return (false, string.Create(CultureInfo.InvariantCulture,
                    $"the modelled pad measures {measured[1]:0} x {measured[0]:0} mm where the schedule says {scheduled[1]:0} x {scheduled[0]:0} — it may be a different type, or rotated, which makes its bounding box bigger than itself"));
            }
        }

        return (true, string.Empty);
    }

    private static bool HasAnyRebar(Element element) =>
        RebarHostData.GetRebarHostData(element) is { } data && data.GetRebarsInHost().Count > 0;
}
