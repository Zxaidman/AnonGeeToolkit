using AnonGee.Core.Geometry3D;
using AnonGee.Core.Text;

namespace AnonGee.Core.SectionBoxes;

/// <summary>A view a callout can be drawn in.</summary>
/// <param name="Id">View id.</param>
/// <param name="Name">View name.</param>
/// <param name="Kind">"Floor Plan", "Section"... for the list.</param>
/// <param name="CutZ">A plan's cut height (feet, model Z); null for sections, elevations and details.</param>
public sealed record CalloutHost(long Id, string Name, string Kind, double? CutZ);

/// <summary>One callout Create will draw: which box, in which view, under which name.</summary>
/// <param name="Name">View name, unique in the model.</param>
/// <param name="Box">The fitted box.</param>
/// <param name="Host">The view it is drawn in.</param>
public sealed record PlannedCallout(string Name, PlannedBox Box, CalloutHost Host);

/// <summary>
/// Spreads callouts over many views: each box goes into every ticked view that shows it. A plan
/// shows a box when its cut height passes through the box (so a room's callout lands on the
/// plans of its own level only); sections, elevations and details take every box.
/// </summary>
public static class CalloutPlan
{
    /// <summary>Slack on the cut-height test, feet (about 10 mm).</summary>
    private const double Tolerance = 0.03;

    /// <summary>True when <paramref name="host"/> shows <paramref name="box"/>.</summary>
    public static bool Shows(CalloutHost host, OrientedBox box)
    {
        ArgumentNullException.ThrowIfNull(host);
        return host.CutZ is not { } z || (z >= box.MinZ - Tolerance && z <= box.MaxZ + Tolerance);
    }

    /// <summary>
    /// Every box in every host that shows it, named uniquely: the first callout of a box keeps the
    /// box's name, later ones get "name 2", "name 3". At most <see cref="SectionBoxPlan.MaxViews"/>.
    /// </summary>
    /// <param name="boxes">The fitted, named boxes.</param>
    /// <param name="hosts">The ticked views.</param>
    /// <param name="existingNames">View names already in the model.</param>
    public static IReadOnlyList<PlannedCallout> Spread(IReadOnlyList<PlannedBox> boxes, IReadOnlyList<CalloutHost> hosts, IEnumerable<string> existingNames)
    {
        ArgumentNullException.ThrowIfNull(boxes);
        ArgumentNullException.ThrowIfNull(hosts);
        ArgumentNullException.ThrowIfNull(existingNames);
        var taken = existingNames.ToList();
        var planned = new List<PlannedCallout>();
        foreach (var box in boxes)
        {
            foreach (var host in hosts.Where(h => Shows(h, box.Box)))
            {
                if (planned.Count == SectionBoxPlan.MaxViews)
                {
                    return planned;
                }

                var name = ElementNames.Unique(box.Name, taken);
                taken.Add(name);
                planned.Add(new PlannedCallout(name, box, host));
            }
        }

        return planned;
    }
}
