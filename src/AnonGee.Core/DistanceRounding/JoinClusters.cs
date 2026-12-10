namespace AnonGee.Core.DistanceRounding;

/// <summary>
/// Elements joined to each other (core walls) as rigid sets: each set moves as one body or not
/// at all.
/// </summary>
/// <remarks>
/// Ported from RoundElementDist 1.1.0 <c>build_clusters</c> (union-find over geometry joins and
/// wall end joins). A set joined to something outside the selection is "open": moving it will
/// shear at that boundary, which the approval list flags with "!".
/// </remarks>
public sealed class JoinClusters
{
    private readonly Dictionary<long, int> _clusterOf;

    private JoinClusters(IReadOnlyList<IReadOnlyList<long>> clusters, IReadOnlySet<int> open, Dictionary<long, int> clusterOf)
    {
        Clusters = clusters;
        Open = open;
        _clusterOf = clusterOf;
    }

    /// <summary>Every cluster (singletons included), numbered by the first member's position in the selection.</summary>
    public IReadOnlyList<IReadOnlyList<long>> Clusters { get; }

    /// <summary>Indices of clusters joined to an element outside the selection.</summary>
    public IReadOnlySet<int> Open { get; }

    /// <summary>The cluster index of <paramref name="id"/>, or -1 when it was not in the selection.</summary>
    public int ClusterOf(long id) => _clusterOf.TryGetValue(id, out var index) ? index : -1;

    /// <summary>True when <paramref name="cluster"/> has more than one member.</summary>
    public bool IsSet(int cluster) => cluster >= 0 && cluster < Clusters.Count && Clusters[cluster].Count > 1;

    /// <summary>"set 3!" for a joined set (with "!" when open), "-" otherwise.</summary>
    public string Describe(int cluster) =>
        IsSet(cluster)
            ? FormattableString.Invariant($"set {cluster}{(Open.Contains(cluster) ? "!" : string.Empty)}")
            : "-";

    /// <summary>Builds the clusters.</summary>
    /// <param name="ids">The selection, in order.</param>
    /// <param name="neighbours">Ids each element is joined to (inside the selection or not).</param>
    public static JoinClusters Build(IReadOnlyList<long> ids, Func<long, IEnumerable<long>> neighbours)
    {
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(neighbours);
        var index = new Dictionary<long, int>();
        for (var i = 0; i < ids.Count; i++)
        {
            index.TryAdd(ids[i], i);
        }

        var parent = Enumerable.Range(0, ids.Count).ToArray();
        int Find(int a)
        {
            while (parent[a] != a)
            {
                parent[a] = parent[parent[a]];
                a = parent[a];
            }

            return a;
        }

        var outside = new HashSet<int>();
        for (var i = 0; i < ids.Count; i++)
        {
            foreach (var other in neighbours(ids[i]))
            {
                if (other == ids[i])
                {
                    continue;
                }

                if (index.TryGetValue(other, out var j))
                {
                    int ri = Find(i), rj = Find(j);
                    if (ri != rj)
                    {
                        parent[rj] = ri;
                    }
                }
                else
                {
                    outside.Add(i);
                }
            }
        }

        var clusterOfRoot = new Dictionary<int, int>();
        var clusters = new List<List<long>>();
        var open = new HashSet<int>();
        var clusterOf = new Dictionary<long, int>();
        for (var i = 0; i < ids.Count; i++)
        {
            var root = Find(i);
            if (!clusterOfRoot.TryGetValue(root, out var cluster))
            {
                cluster = clusters.Count;
                clusterOfRoot[root] = cluster;
                clusters.Add([]);
            }

            clusters[cluster].Add(ids[i]);
            clusterOf[ids[i]] = cluster;
            if (outside.Contains(i))
            {
                open.Add(cluster);
            }
        }

        return new JoinClusters(clusters, open, clusterOf);
    }
}
