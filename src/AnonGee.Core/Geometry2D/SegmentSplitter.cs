namespace AnonGee.Core.Geometry2D;

/// <summary>
/// Cuts a bag of plan segments at every crossing and every collinear overlap end, so the
/// pieces meet only at their end points and can become the edges of a planar graph.
/// </summary>
/// <remarks>
/// Ported from Draw Floor 1.4.1 (<c>split_all</c>, <c>pair_cuts</c>). A uniform grid keeps the
/// pair test near-linear: only segments sharing a cell are compared.
/// </remarks>
public static class SegmentSplitter
{
    /// <summary>Intersection parameters within this much outside [0, 1] still count (a touching end).</summary>
    private const double EndSlack = 0.001;

    /// <summary>Cuts closer than this to an end are ignored (the end itself is already a node).</summary>
    private const double CutEpsilon = 1.0e-7;

    /// <summary>Splits <paramref name="segments"/> at every intersection.</summary>
    /// <param name="segments">The input segments, in feet.</param>
    /// <param name="snap">Distance under which two parallel segments count as collinear.</param>
    /// <param name="shortCurve">Pieces this short or shorter are dropped (Revit's short-curve tolerance).</param>
    public static IReadOnlyList<Segment2> Split(IReadOnlyList<Segment2> segments, double snap, double shortCurve)
    {
        ArgumentNullException.ThrowIfNull(segments);
        var grid = new SegmentGrid(PickCellSize(segments));
        for (var i = 0; i < segments.Count; i++)
        {
            grid.Add(i, segments[i]);
        }

        var cuts = new List<double>[segments.Count];
        for (var i = 0; i < cuts.Length; i++)
        {
            cuts[i] = [];
        }

        for (var i = 0; i < segments.Count; i++)
        {
            foreach (var j in grid.Query(segments[i]))
            {
                if (j <= i)
                {
                    continue;
                }

                foreach (var (t, u) in PairCuts(segments[i], segments[j], snap))
                {
                    if (t is { } tv && tv > CutEpsilon && tv < 1.0 - CutEpsilon)
                    {
                        cuts[i].Add(tv);
                    }

                    if (u is { } uv && uv > CutEpsilon && uv < 1.0 - CutEpsilon)
                    {
                        cuts[j].Add(uv);
                    }
                }
            }
        }

        var pieces = new List<Segment2>(segments.Count * 2);
        for (var i = 0; i < segments.Count; i++)
        {
            var segment = segments[i];
            var parameters = cuts[i].Append(0.0).Append(1.0).Distinct().Order().ToList();
            for (var k = 0; k < parameters.Count - 1; k++)
            {
                double t0 = parameters[k], t1 = parameters[k + 1];
                if (t1 - t0 < 1.0e-9)
                {
                    continue;
                }

                var a = segment.A.Lerp(segment.B, t0);
                var b = segment.A.Lerp(segment.B, t1);
                if (a.DistanceTo(b) > shortCurve)
                {
                    pieces.Add(new Segment2(a, b, segment.Source));
                }
            }
        }

        return pieces;
    }

    /// <summary>
    /// Where <paramref name="a"/> and <paramref name="b"/> cut each other, as parameters along
    /// each (null when the cut does not apply to that segment).
    /// </summary>
    internal static IEnumerable<(double? T, double? U)> PairCuts(Segment2 a, Segment2 b, double snap)
    {
        var ra = a.B - a.A;
        var rb = b.B - b.A;
        var denominator = ra.Cross(rb);
        var delta = b.A - a.A;

        if (Math.Abs(denominator) > 1.0e-12)
        {
            var t = delta.Cross(rb) / denominator;
            var u = delta.Cross(ra) / denominator;
            if (t >= -EndSlack && t <= 1.0 + EndSlack && u >= -EndSlack && u <= 1.0 + EndSlack)
            {
                yield return (t, u);
            }

            yield break;
        }

        // Parallel. Only collinear overlaps (within snap) cut: each segment is cut where the
        // other one's ends project onto it.
        var lengthA = ra.Length;
        if (lengthA < 1.0e-9 || Math.Abs(ra.Cross(delta)) / lengthA > snap)
        {
            yield break;
        }

        foreach (var point in new[] { b.A, b.B })
        {
            yield return ((point - a.A).Dot(ra) / (lengthA * lengthA), null);
        }

        var lengthB = rb.Length;
        if (lengthB > 1.0e-9)
        {
            foreach (var point in new[] { a.A, a.B })
            {
                yield return (null, (point - b.A).Dot(rb) / (lengthB * lengthB));
            }
        }
    }

    /// <summary>Twice the median segment length, clamped to 1..20 ft.</summary>
    internal static double PickCellSize(IReadOnlyList<Segment2> segments)
    {
        if (segments.Count == 0)
        {
            return 2.0;
        }

        var lengths = segments.Select(s => s.Length).Order().ToList();
        var median = lengths[lengths.Count / 2];
        return Math.Max(1.0, Math.Min(20.0, median * 2.0));
    }

    private sealed class SegmentGrid(double cell)
    {
        private readonly Dictionary<(int, int), List<int>> _buckets = [];

        public void Add(int index, Segment2 segment)
        {
            var (i0, i1, j0, j1) = Range(segment);
            for (var i = i0; i <= i1; i++)
            {
                for (var j = j0; j <= j1; j++)
                {
                    if (!_buckets.TryGetValue((i, j), out var list))
                    {
                        list = [];
                        _buckets[(i, j)] = list;
                    }

                    list.Add(index);
                }
            }
        }

        public HashSet<int> Query(Segment2 segment)
        {
            var found = new HashSet<int>();
            var (i0, i1, j0, j1) = Range(segment);
            for (var i = i0; i <= i1; i++)
            {
                for (var j = j0; j <= j1; j++)
                {
                    if (_buckets.TryGetValue((i, j), out var list))
                    {
                        found.UnionWith(list);
                    }
                }
            }

            return found;
        }

        private (int, int, int, int) Range(Segment2 s) =>
            (Cell(Math.Min(s.A.X, s.B.X)), Cell(Math.Max(s.A.X, s.B.X)),
             Cell(Math.Min(s.A.Y, s.B.Y)), Cell(Math.Max(s.A.Y, s.B.Y)));

        private int Cell(double value) => (int)Math.Floor(value / cell);
    }
}
