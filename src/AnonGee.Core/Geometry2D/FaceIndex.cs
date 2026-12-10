namespace AnonGee.Core.Geometry2D;

/// <summary>The face a click landed in, and its area in square feet.</summary>
/// <param name="Cycle">Node indices of the face.</param>
/// <param name="Area">Unsigned area, ft².</param>
public sealed record FaceHit(IReadOnlyList<int> Cycle, double Area);

/// <summary>Finds the smallest face containing a point, through a bounding-box grid.</summary>
/// <remarks>Ported from Draw Floor 1.4.1 <c>FaceIndex</c> (40 ft cells).</remarks>
public sealed class FaceIndex
{
    private readonly IReadOnlyList<Point2> _points;
    private readonly IReadOnlyList<int[]> _faces;
    private readonly double _cell;
    private readonly (double MinX, double MinY, double MaxX, double MaxY)[] _boxes;
    private readonly Dictionary<(int, int), List<int>> _buckets = [];

    /// <summary>Indexes <paramref name="faces"/>.</summary>
    public FaceIndex(IReadOnlyList<Point2> points, IReadOnlyList<int[]> faces, double cell = 40.0)
    {
        _points = points ?? throw new ArgumentNullException(nameof(points));
        _faces = faces ?? throw new ArgumentNullException(nameof(faces));
        _cell = cell;
        _boxes = new (double, double, double, double)[faces.Count];
        for (var index = 0; index < faces.Count; index++)
        {
            var cycle = faces[index];
            var box = (cycle.Min(n => points[n].X), cycle.Min(n => points[n].Y), cycle.Max(n => points[n].X), cycle.Max(n => points[n].Y));
            _boxes[index] = box;
            for (var i = Cell(box.Item1); i <= Cell(box.Item3); i++)
            {
                for (var j = Cell(box.Item2); j <= Cell(box.Item4); j++)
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
    }

    /// <summary>The smallest face containing (<paramref name="x"/>, <paramref name="y"/>), or null.</summary>
    public FaceHit? Find(double x, double y)
    {
        if (!_buckets.TryGetValue((Cell(x), Cell(y)), out var candidates))
        {
            return null;
        }

        FaceHit? best = null;
        foreach (var index in candidates)
        {
            var (minX, minY, maxX, maxY) = _boxes[index];
            if (x < minX || x > maxX || y < minY || y > maxY)
            {
                continue;
            }

            var cycle = _faces[index];
            if (!Polygon.Contains(_points, cycle, x, y))
            {
                continue;
            }

            var area = Math.Abs(Polygon.SignedArea(_points, cycle));
            if (best is null || area < best.Area)
            {
                best = new FaceHit(cycle, area);
            }
        }

        return best;
    }

    /// <summary>Distance from the point to the nearest face's vertex centre, or null when there are no faces.</summary>
    public double? NearestFaceDistance(double x, double y)
    {
        double? best = null;
        var click = new Point2(x, y);
        foreach (var cycle in _faces)
        {
            var d = Polygon.VertexCentre(_points, cycle).DistanceTo(click);
            if (best is null || d < best)
            {
                best = d;
            }
        }

        return best;
    }

    private int Cell(double value) => (int)Math.Floor(value / _cell);
}
