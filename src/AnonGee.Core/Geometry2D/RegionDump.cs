namespace AnonGee.Core.Geometry2D;

/// <summary>One face in a diagnostic dump.</summary>
/// <param name="Nodes">Node indices.</param>
/// <param name="AreaSqft">Unsigned area, ft², rounded to 4 places.</param>
/// <param name="Centroid">Vertex centre, rounded to 4 places.</param>
/// <param name="ContainsClick">Whether the click lies inside.</param>
public sealed record DumpFace(IReadOnlyList<int> Nodes, double AreaSqft, IReadOnlyList<double> Centroid, bool ContainsClick);

/// <summary>
/// Everything within a radius of a click that failed (or succeeded, on request): nodes, edges
/// with their sources, and the faces near it. Serialised to JSON so a missing region can be
/// diagnosed without Revit.
/// </summary>
/// <param name="Note">Why the dump was written.</param>
/// <param name="Click">Click position, ft.</param>
/// <param name="RadiusFt">Half-size of the square window around the click.</param>
/// <param name="CurveSources">Every curve source, in table order.</param>
/// <param name="Nodes">Node index → position, for nodes in the window.</param>
/// <param name="Edges">[a, b, source] for edges touching the window.</param>
/// <param name="FacesNearClick">Faces whose box overlaps the window, smallest first.</param>
/// <param name="ChosenFaceNodes">The face the tool picked, if any.</param>
public sealed record RegionDump(
    string Note,
    IReadOnlyList<double> Click,
    double RadiusFt,
    IReadOnlyList<string> CurveSources,
    IReadOnlyDictionary<string, IReadOnlyList<double>> Nodes,
    IReadOnlyList<IReadOnlyList<int>> Edges,
    IReadOnlyList<DumpFace> FacesNearClick,
    IReadOnlyList<int>? ChosenFaceNodes)
{
    /// <summary>Default window half-size, ft (Draw Floor's <c>EXPORT_RADIUS</c>).</summary>
    public const double DefaultRadius = 40.0;

    /// <summary>Collects the dump around (<paramref name="x"/>, <paramref name="y"/>).</summary>
    public static RegionDump Around(RegionMap map, double x, double y, string note, IReadOnlyList<int>? chosen = null, double radius = DefaultRadius)
    {
        ArgumentNullException.ThrowIfNull(map);
        var points = map.Graph.Points;
        var nodes = new Dictionary<string, IReadOnlyList<double>>();
        var near = new HashSet<int>();
        for (var i = 0; i < points.Count; i++)
        {
            if (Math.Abs(points[i].X - x) <= radius && Math.Abs(points[i].Y - y) <= radius)
            {
                near.Add(i);
                nodes[i.ToString(System.Globalization.CultureInfo.InvariantCulture)] = [Math.Round(points[i].X, 5), Math.Round(points[i].Y, 5)];
            }
        }

        var edges = map.Graph.EdgeSources
            .Where(e => near.Contains(e.Key.Item1) || near.Contains(e.Key.Item2))
            .Select(e => (IReadOnlyList<int>)[e.Key.Item1, e.Key.Item2, e.Value])
            .ToList();

        var faces = new List<DumpFace>();
        foreach (var cycle in map.Faces)
        {
            var xs = cycle.Select(n => points[n].X).ToList();
            var ys = cycle.Select(n => points[n].Y).ToList();
            if (xs.Max() < x - radius || xs.Min() > x + radius || ys.Max() < y - radius || ys.Min() > y + radius)
            {
                continue;
            }

            var centre = Polygon.VertexCentre(points, cycle);
            faces.Add(new DumpFace(
                cycle,
                Math.Round(Math.Abs(Polygon.SignedArea(points, cycle)), 4),
                [Math.Round(centre.X, 4), Math.Round(centre.Y, 4)],
                Polygon.Contains(points, cycle, x, y)));
        }

        return new RegionDump(
            note,
            [Math.Round(x, 5), Math.Round(y, 5)],
            radius,
            map.Sources.Describe(),
            nodes,
            edges,
            faces.OrderBy(f => f.AreaSqft).ToList(),
            chosen?.ToList());
    }
}
