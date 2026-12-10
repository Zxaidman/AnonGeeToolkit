using System.Globalization;
using AnonGee.Core.Geometry2D;
using AnonGee.Core.Units;

namespace AnonGee.Core.DistanceRounding;

/// <summary>One move the user approves or rejects.</summary>
/// <param name="IsSet">True for a joined set moved as one rigid body.</param>
/// <param name="MemberIds">Elements moved together.</param>
/// <param name="Vector">Translation in plan, feet.</param>
/// <param name="Text">The approval-list row.</param>
/// <param name="Row">For a single element, the measurement behind the move (dimensions use it).</param>
public sealed record CorrectionAction(bool IsSet, IReadOnlyList<long> MemberIds, Point2 Vector, string Text, DistanceRow? Row);

/// <summary>Turns measured rows into moves.</summary>
/// <remarks>
/// Ported from RoundElementDist 1.1.0 <c>main</c>, step 6. A joined set moves as one rigid body:
/// in each group it takes part in, the member nearest the datum controls the shift, and the
/// per-group shifts are summed into one translation, so a set spanning two directions gets a
/// combined vector.
/// </remarks>
public static class CorrectionPlanner
{
    /// <summary>Plans one action per single element to fix, then one per joined set.</summary>
    /// <param name="rows">Every measured row.</param>
    /// <param name="clusters">Join clusters of the selection.</param>
    /// <param name="groups">The groups the rows' <see cref="DistanceRow.Group"/> index into.</param>
    public static IReadOnlyList<CorrectionAction> Plan(IReadOnlyList<DistanceRow> rows, JoinClusters clusters, IReadOnlyList<DirectionGroup> groups)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(clusters);
        ArgumentNullException.ThrowIfNull(groups);

        var actions = new List<CorrectionAction>();
        var sets = new SortedDictionary<int, List<DistanceRow>>();
        foreach (var row in rows.Where(r => r.Status == DistanceStatus.Fix))
        {
            if (clusters.IsSet(row.Cluster))
            {
                if (!sets.TryGetValue(row.Cluster, out var list))
                {
                    list = [];
                    sets[row.Cluster] = list;
                }

                list.Add(row);
                continue;
            }

            var group = groups[row.Group];
            var vector = group.Axis * Length.MmToFeet(row.DeltaMm * row.Side);
            var text = string.Create(CultureInfo.InvariantCulture,
                $"{row.Id}  {row.Category} · {group.Label}   {row.CurrentText} → {row.TargetText} mm  ({row.DeltaText})");
            actions.Add(new CorrectionAction(false, [row.Id], vector, text, row));
        }

        foreach (var (cluster, members) in sets)
        {
            var vector = Point2.Zero;
            var parts = new List<string>();
            foreach (var byGroup in members.GroupBy(r => r.Group).OrderBy(g => g.Key))
            {
                var control = byGroup.MinBy(r => r.CurrentMm)!;
                var deltas = byGroup.Select(r => r.DeltaMm).ToList();
                var group = groups[byGroup.Key];
                vector += group.Axis * Length.MmToFeet(control.DeltaMm * control.Side);
                parts.Add(string.Create(CultureInfo.InvariantCulture,
                    $"{group.Label} {control.DeltaText} (spread {deltas.Max() - deltas.Min():0.000})"));
            }

            var ids = clusters.Clusters[cluster];
            var open = clusters.Open.Contains(cluster) ? "!" : string.Empty;
            var text = string.Create(CultureInfo.InvariantCulture,
                $"SET {cluster}{open}  {ids.Count} elements, rigid move:  {string.Join("   ", parts)}");
            actions.Add(new CorrectionAction(true, ids, vector, text, null));
        }

        return actions;
    }
}
