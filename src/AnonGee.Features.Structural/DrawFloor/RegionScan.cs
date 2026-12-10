using System.Diagnostics;
using AnonGee.Core.Geometry2D;
using AnonGee.Core.Results;
using AnonGee.UI.Progress;
using Autodesk.Revit.DB;

namespace AnonGee.Features.Structural.DrawFloor;

/// <summary>The regions of one plan view and how they were found.</summary>
/// <param name="Map">Regions bounded by the inner faces of the beams and columns.</param>
/// <param name="Elements">Beams and columns read.</param>
/// <param name="Detail">Detail level the geometry was read at.</param>
/// <param name="ExactReads">Elements read from their own geometry.</param>
/// <param name="TemplateHits">Elements that reused a sibling's footprint.</param>
/// <param name="NoGeometry">Elements with no usable solid.</param>
/// <param name="ReadTime">Time spent reading geometry.</param>
/// <param name="GraphTime">Time spent building regions.</param>
/// <param name="ScannedAt">When the scan ran.</param>
internal sealed record RegionScan(
    RegionMap Map,
    int Elements,
    ViewDetailLevel Detail,
    int ExactReads,
    int TemplateHits,
    int NoGeometry,
    TimeSpan ReadTime,
    TimeSpan GraphTime,
    DateTime ScannedAt)
{
    /// <summary>Adds the scan statistics to <paramref name="report"/> (Draw Floor's DEBUG summary).</summary>
    public void Describe(RunReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        var reads = ExactReads + TemplateHits;
        report.Fact("Detail level read", Detail.ToString())
            .Fact("Beams and columns", Elements)
            .Fact("No geometry", NoGeometry)
            .Fact("Exact reads / reused", FormattableString.Invariant($"{ExactReads} / {TemplateHits} ({(reads == 0 ? 0 : 100.0 * TemplateHits / reads):0}% reused)"))
            .Fact("Distinct arcs", Map.Sources.ArcCount)
            .Fact("Segments → split", FormattableString.Invariant($"{Map.SegmentCount} → {Map.PieceCount}"))
            .Fact("Nodes (before pruning)", FormattableString.Invariant($"{Map.Graph.NodeCount} ({Map.Graph.RawNodeCount})"))
            .Fact("Regions traced / usable", FormattableString.Invariant($"{Map.TracedFaceCount} / {Map.Faces.Count}"))
            .Fact("Read / graph time", FormattableString.Invariant($"{ReadTime.TotalSeconds:0.0} s / {GraphTime.TotalSeconds:0.0} s"));
    }
}

/// <summary>Why a scan produced no regions.</summary>
internal sealed class RegionScanException(string message) : Exception(message);

/// <summary>
/// Reads the beams and columns visible in a plan view into a <see cref="RegionMap"/>, reusing
/// the last scan of the same view and elements unless asked to rescan.
/// </summary>
/// <remarks>
/// The session cache (Draw Floor 1.2.0) keys on the model, view, detail level and the exact set
/// of element ids; moving an element without adding or removing one keeps the old scan, which
/// is why the type dialog offers "Rescan geometry" and Shift-click forces one.
/// </remarks>
internal sealed class RegionScanner
{
    private static readonly BuiltInCategory[] Categories = [BuiltInCategory.OST_StructuralFraming, BuiltInCategory.OST_StructuralColumns];

    private readonly IProgressService _progress;
    private (string Signature, RegionScan Scan)? _cache;

    /// <summary>Creates the scanner. One instance per session holds the cache.</summary>
    public RegionScanner(IProgressService progress) =>
        _progress = progress ?? throw new ArgumentNullException(nameof(progress));

    /// <summary>Scans <paramref name="view"/>, or returns the cached scan.</summary>
    /// <param name="view">The plan view.</param>
    /// <param name="force">Ignore the cache.</param>
    /// <param name="reused">True when the cached scan was returned.</param>
    /// <exception cref="RegionScanException">Nothing to build regions from.</exception>
    /// <exception cref="System.OperationCanceledException">The user cancelled the progress window.</exception>
    internal RegionScan Scan(ViewPlan view, bool force, out bool reused)
    {
        ArgumentNullException.ThrowIfNull(view);
        var document = view.Document;
        var detail = FootprintReader.DetailFor(view);
        var elements = Categories
            .SelectMany(c => new FilteredElementCollector(document, view.Id).OfCategory(c).WhereElementIsNotElementType().ToElements())
            .ToList();
        if (elements.Count == 0)
        {
            throw new RegionScanException("No structural framing or columns are visible in this view.");
        }

        var signature = Signature(document, view, detail, elements);
        if (!force && _cache is { } cache && cache.Signature == signature)
        {
            reused = true;
            return cache.Scan;
        }

        reused = false;
        var shortCurve = document.Application.ShortCurveTolerance;
        var sources = new CurveSourceTable();
        var reader = new FootprintReader(sources, detail, shortCurve);
        var clock = Stopwatch.StartNew();
        var segments = _progress.Run("Draw Floor", scope =>
        {
            scope.SetTotal(elements.Count);
            var all = new List<Segment2>();
            foreach (var element in elements)
            {
                scope.CancellationToken.ThrowIfCancellationRequested();
                all.AddRange(reader.Read(element));
                scope.Advance("Reading beams and columns...");
            }

            return all;
        });
        var readTime = clock.Elapsed;

        if (segments.Count == 0)
        {
            throw new RegionScanException("No usable geometry was found on the beams and columns.");
        }

        clock.Restart();
        var map = RegionMap.Build(segments, sources, snap: shortCurve, shortCurve: shortCurve);
        if (map.Graph.NodeCount == 0)
        {
            throw new RegionScanException("No closed regions found: every edge was a dead end.");
        }

        if (map.Faces.Count == 0)
        {
            throw new RegionScanException("The graph built, but no enclosed regions came out of it.");
        }

        var scan = new RegionScan(map, elements.Count, detail, reader.ExactReads, reader.TemplateHits, reader.NoGeometry, readTime, clock.Elapsed, DateTime.Now);
        _cache = (signature, scan);
        return scan;
    }

    private static string Signature(Document document, View view, ViewDetailLevel detail, IEnumerable<Element> elements)
    {
        var hash = new HashCode();
        var count = 0;
        foreach (var id in elements.Select(e => e.Id.Value).Order())
        {
            hash.Add(id);
            count++;
        }

        return FormattableString.Invariant($"{document.PathName}|{document.Title}|{view.Id.Value}|{detail}|{count}|{hash.ToHashCode()}");
    }
}
