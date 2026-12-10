namespace AnonGee.Core.Bulk.Purge;

/// <summary>One element Bulk Purge found unused.</summary>
/// <param name="Id">Element id.</param>
/// <param name="Name">Its name.</param>
/// <param name="KindKey">Its <see cref="BulkKindInfo.Key"/>, or <see cref="PurgePlan.OtherKey"/>.</param>
/// <param name="Detail">Family, category or type, for the preview.</param>
/// <param name="Pass">1 when unused now; 2+ when unused only after the earlier passes are purged.</param>
public sealed record PurgeCandidate(long Id, string Name, string KindKey, string Detail, int Pass = 1);

/// <summary>A group of the purge list, as the window shows it.</summary>
/// <param name="Key">Kind key.</param>
/// <param name="Title">"Family Types".</param>
/// <param name="Count">Candidates in the group.</param>
public sealed record PurgeGroup(string Key, string Title, int Count);

/// <summary>Groups and previews Bulk Purge candidates.</summary>
public static class PurgePlan
{
    /// <summary>Kind key for unused elements outside the built-in kinds (Revit's own purge list covers more).</summary>
    public const string OtherKey = "Other";

    /// <summary>Groups in drop-down order; empty groups are left out, "Other" goes last.</summary>
    public static IReadOnlyList<PurgeGroup> Groups(IEnumerable<PurgeCandidate> candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        var counts = candidates.GroupBy(c => c.KindKey).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        var groups = BulkKinds.All
            .Where(k => counts.ContainsKey(k.Key))
            .Select(k => new PurgeGroup(k.Key, k.Title, counts[k.Key]))
            .ToList();
        if (counts.TryGetValue(OtherKey, out var other))
        {
            groups.Add(new PurgeGroup(OtherKey, "Other unused", other));
        }

        return groups;
    }

    /// <summary>Preview rows: every candidate is a change (deleted); later passes say so.</summary>
    public static IReadOnlyList<PreviewRow> Preview(IEnumerable<PurgeCandidate> candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        return candidates.Select(c => new PreviewRow(
            c.Id, c.Name, c.Detail, "Purged", ChangeState.Change,
            c.Pass > 1 ? $"Unused once pass {c.Pass - 1} is purged" : string.Empty)).ToList();
    }
}
