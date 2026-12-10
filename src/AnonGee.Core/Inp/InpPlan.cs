using System.Globalization;
using AnonGee.Core.Geometry2D;
using AnonGee.Core.Structural;

namespace AnonGee.Core.Inp;

/// <summary>
/// What differs between the two tools that build from an .inp file. Everything else (parsing,
/// sizing, matching, placing, joining) is one path.
/// </summary>
/// <param name="Naming">How new levels are named.</param>
/// <param name="ColumnTypeFormat">A column type's name from width and depth ({0} and {1}, whole mm).</param>
/// <param name="BeamTypeFormat">A beam type's name from width and depth.</param>
/// <param name="SlabTypeFormat">A floor type's name from thickness ({0}, whole mm).</param>
/// <param name="MinSlabThicknessMm">A slab thinner than this is built this thick.</param>
/// <param name="RenameExistingLevels">Also rename a level that already stands at a needed elevation.</param>
/// <param name="InsetSlabsToBeams">Pull each slab edge in to the face of the nearest parallel beam.</param>
/// <param name="JoinSlabs">Join slabs to the columns and beams they meet (columns and beams are always joined).</param>
public sealed record InpBuildOptions(
    InpLevelNaming Naming,
    string ColumnTypeFormat,
    string BeamTypeFormat,
    string SlabTypeFormat,
    double MinSlabThicknessMm,
    bool RenameExistingLevels,
    bool InsetSlabsToBeams,
    bool JoinSlabs)
{
    /// <summary>
    /// BIM Generation: the user picks the base types; sections are named "300 X 600" and floors
    /// "200 mm"; every level at a needed elevation takes the sequence's name.
    /// </summary>
    public static InpBuildOptions BimGeneration(InpLevelNaming naming, bool insetSlabs = true) =>
        new(naming, "{0} X {1}", "{0} X {1}", "{0} mm", 1.0, RenameExistingLevels: true, InsetSlabsToBeams: insetSlabs, JoinSlabs: false);

    /// <summary>
    /// FramewinToBIM: concrete types are detected; sections are named "300x600mm" and floors
    /// "200mm RCC SLAB" (never thinner than 125); only new levels are named; slabs stop at the
    /// beams and are joined.
    /// </summary>
    public static InpBuildOptions Framewin(InpLevelNaming naming) =>
        new(naming, "{0}x{1}mm", "{0}x{1}mm", "{0}mm RCC SLAB", 125.0, RenameExistingLevels: false, InsetSlabsToBeams: true, JoinSlabs: true);
}

/// <summary>A level the file needs.</summary>
/// <param name="ElevationM">As the file gives it, metres.</param>
/// <param name="ElevationMm">Whole millimetres.</param>
/// <param name="Name">The name a new level gets.</param>
public sealed record InpLevelSpec(double ElevationM, long ElevationMm, string Name);

/// <summary>A column to place.</summary>
/// <param name="Name">The file's name.</param>
/// <param name="Key">What it is matched on next run (written to Comments): "C12 @0.0m".</param>
/// <param name="WidthMm">Section width.</param>
/// <param name="DepthMm">Section depth.</param>
/// <param name="CentreMm">Where it stands.</param>
/// <param name="BaseMm">Base level elevation.</param>
/// <param name="TopMm">Top level elevation.</param>
/// <param name="TypeName">The sized type's name.</param>
public sealed record InpColumnSpec(string Name, string Key, long WidthMm, long DepthMm, Point2 CentreMm, long BaseMm, long TopMm, string TypeName);

/// <summary>A beam to place.</summary>
/// <param name="Name">The file's name.</param>
/// <param name="Key">"01 1ST LVL. B4 @3.2m", written to Comments and Mark.</param>
/// <param name="WidthMm">The footprint's short side.</param>
/// <param name="DepthMm">Top minus soffit.</param>
/// <param name="StartMm">Middle of one short side.</param>
/// <param name="EndMm">Middle of the other.</param>
/// <param name="TopMm">Its level.</param>
/// <param name="TypeName">The sized type's name.</param>
public sealed record InpBeamSpec(string Name, string Key, long WidthMm, long DepthMm, Point2 StartMm, Point2 EndMm, long TopMm, string TypeName);

/// <summary>A slab to place, before any inset.</summary>
/// <param name="Name">The file's name.</param>
/// <param name="Key">"S3 @3.2m", written to Comments.</param>
/// <param name="ThicknessMm">Top minus bottom, never under the minimum.</param>
/// <param name="CornersMm">The file's four corners in plan.</param>
/// <param name="TopMm">Its level: the profile is the top face and the floor extrudes down.</param>
/// <param name="TypeName">The floor type's name.</param>
public sealed record InpSlabSpec(string Name, string Key, long ThicknessMm, IReadOnlyList<Point2> CornersMm, long TopMm, string TypeName);

/// <summary>A beam already in the model, as the slab inset sees it (mm).</summary>
/// <param name="Start">One end, plan.</param>
/// <param name="End">The other.</param>
/// <param name="ZMm">Its height (the average of the ends).</param>
/// <param name="WidthMm">Section width, or null.</param>
public sealed record InsetBeam(Point2 Start, Point2 End, double ZMm, double? WidthMm);

/// <summary>Everything an .inp file asks for, in millimetres, decided without Revit.</summary>
/// <param name="Levels">Levels, lowest first.</param>
/// <param name="Columns">Columns.</param>
/// <param name="Beams">Beams.</param>
/// <param name="Slabs">Slabs.</param>
/// <param name="Notes">Blocks skipped and why.</param>
public sealed record InpPlan(
    IReadOnlyList<InpLevelSpec> Levels,
    IReadOnlyList<InpColumnSpec> Columns,
    IReadOnlyList<InpBeamSpec> Beams,
    IReadOnlyList<InpSlabSpec> Slabs,
    IReadOnlyList<string> Notes)
{
    /// <summary>A beam whose two short-side midpoints are closer than this (0.01 ft) has no length.</summary>
    public const double MinimumBeamMm = 3.048;

    /// <summary>A beam narrower than this in the file is given this width (BIM Generation's rule).</summary>
    public const long FallbackBeamWidthMm = 200;

    /// <summary>A beam within this height of a slab's top can be the beam its edge stops at.</summary>
    public const double InsetHeightToleranceMm = 1000.0;

    /// <summary>A beam further than this from a slab edge is not that edge's beam (15 ft).</summary>
    public const double InsetReachMm = 4572.0;

    /// <summary>Works out every level, column, beam and slab the file describes.</summary>
    public static InpPlan From(InpModel model, InpBuildOptions options)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(options);
        var names = options.Naming.Names(model.Elevations());
        var levels = names.Select(p => new InpLevelSpec(p.Key, Mm(p.Key), p.Value)).ToList();
        var notes = new List<string>();

        var columns = new List<InpColumnSpec>();
        foreach (var column in model.Columns)
        {
            var p = column.Points;
            var width = DistanceMm(p[0], p[1]);
            var depth = DistanceMm(p[1], p[2]);
            if (width == 0)
            {
                width = DistanceMm(p[0], p[3]);
            }

            if (depth == 0)
            {
                depth = width;
            }

            if (width == 0)
            {
                notes.Add($"Column {column.Name}: its four corners are one point, so it has no section.");
                continue;
            }

            var centre = new Point2(Mm(p.Average(q => q.X)), Mm(p.Average(q => q.Y)));
            columns.Add(new InpColumnSpec(column.Name, $"{column.Name} @{F1(column.BottomM)}m", width, depth, centre, Mm(column.BottomM), Mm(column.TopM), Format(options.ColumnTypeFormat, width, depth)));
        }

        var beams = new List<InpBeamSpec>();
        foreach (var beam in model.Beams)
        {
            var p = beam.Points;
            var edges = Enumerable.Range(0, 4)
                .Select(i => (Length: DistanceMm(p[i], p[(i + 1) % 4]), A: p[i], B: p[(i + 1) % 4]))
                .OrderBy(e => e.Length)
                .ToList();
            var width = edges[0].Length > 0 ? edges[0].Length : FallbackBeamWidthMm;
            var depth = Math.Max(Mm(Math.Abs(beam.TopM - p[0].Z)), 1);
            var start = Middle(edges[0].A, edges[0].B);
            var end = Middle(edges[1].A, edges[1].B);
            if ((end - start).Length < MinimumBeamMm)
            {
                notes.Add($"Beam {beam.Name}: its two ends are the same point, so it was skipped.");
                continue;
            }

            var levelName = names.TryGetValue(beam.TopM, out var n) ? n : "Lv";
            beams.Add(new InpBeamSpec(beam.Name, $"{levelName} {beam.Name} @{F1(beam.TopM)}m", width, depth, start, end, Mm(beam.TopM), Format(options.BeamTypeFormat, width, depth)));
        }

        var slabs = new List<InpSlabSpec>();
        foreach (var slab in model.Slabs)
        {
            var thickness = (long)Math.Round(Math.Max((slab.TopM - slab.BottomM) * 1000.0, options.MinSlabThicknessMm), MidpointRounding.ToEven);
            var corners = slab.Points.Select(q => new Point2(Mm(q.X), Mm(q.Y))).ToList();
            slabs.Add(new InpSlabSpec(slab.Name, $"{slab.Name} @{F1(slab.TopM)}m", thickness, corners, Mm(slab.TopM), Format(options.SlabTypeFormat, thickness)));
        }

        return new InpPlan(levels, columns, beams, slabs, notes);
    }

    /// <summary>
    /// The slab's plan rectangle with each edge pulled in by half the width of the nearest
    /// parallel beam within reach (at the slab's height, overlapping the edge), so the slab
    /// stops at the beam face instead of being counted twice inside it. Null when nothing is left.
    /// </summary>
    public static IReadOnlyList<Point2>? InsetToBeams(IReadOnlyList<Point2> corners, double topMm, IReadOnlyList<InsetBeam> beams)
    {
        ArgumentNullException.ThrowIfNull(corners);
        ArgumentNullException.ThrowIfNull(beams);
        var minX = corners.Min(c => c.X);
        var maxX = corners.Max(c => c.X);
        var minY = corners.Min(c => c.Y);
        var maxY = corners.Max(c => c.Y);
        var left = HalfWidth(new Point2(minX, minY), new Point2(minX, maxY), horizontal: false, topMm, beams);
        var right = HalfWidth(new Point2(maxX, minY), new Point2(maxX, maxY), horizontal: false, topMm, beams);
        var bottom = HalfWidth(new Point2(minX, minY), new Point2(maxX, minY), horizontal: true, topMm, beams);
        var top = HalfWidth(new Point2(minX, maxY), new Point2(maxX, maxY), horizontal: true, topMm, beams);
        return Placement.Rectangle(new Point2(minX, minY), new Point2(maxX, maxY), left, right, bottom, top);
    }

    /// <summary>Distance between two points in metres, in whole millimetres (half to even).</summary>
    public static long DistanceMm(Point3 a, Point3 b)
    {
        var dx = a.X - b.X;
        var dy = a.Y - b.Y;
        var dz = a.Z - b.Z;
        return (long)Math.Round(Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz)) * 1000.0, MidpointRounding.ToEven);
    }

    /// <summary>Metres to whole millimetres (half to even).</summary>
    public static long Mm(double metres) => (long)Math.Round(metres * 1000.0, MidpointRounding.ToEven);

    private static Point2 Middle(Point3 a, Point3 b) => new(Mm((a.X + b.X) / 2.0), Mm((a.Y + b.Y) / 2.0));

    private static string F1(double value) => value.ToString("0.0", CultureInfo.InvariantCulture);

    private static string Format(string format, params object[] values) => string.Format(CultureInfo.InvariantCulture, format, values);

    private static double HalfWidth(Point2 start, Point2 end, bool horizontal, double zMm, IReadOnlyList<InsetBeam> beams)
    {
        var best = double.PositiveInfinity;
        var half = 0.0;
        foreach (var beam in beams)
        {
            if (Math.Abs(beam.ZMm - zMm) > InsetHeightToleranceMm)
            {
                continue;
            }

            var beamHorizontal = Math.Abs(beam.Start.Y - beam.End.Y) < Math.Abs(beam.Start.X - beam.End.X);
            if (beamHorizontal != horizontal)
            {
                continue;
            }

            double distance;
            if (horizontal)
            {
                if (Math.Max(beam.Start.X, beam.End.X) < Math.Min(start.X, end.X) || Math.Min(beam.Start.X, beam.End.X) > Math.Max(start.X, end.X))
                {
                    continue;
                }

                distance = Math.Abs(beam.Start.Y - start.Y);
            }
            else
            {
                if (Math.Max(beam.Start.Y, beam.End.Y) < Math.Min(start.Y, end.Y) || Math.Min(beam.Start.Y, beam.End.Y) > Math.Max(start.Y, end.Y))
                {
                    continue;
                }

                distance = Math.Abs(beam.Start.X - start.X);
            }

            if (distance > InsetReachMm || beam.WidthMm is not { } width || width <= 0 || distance >= best)
            {
                continue;
            }

            best = distance;
            half = width / 2.0;
        }

        return half;
    }
}
