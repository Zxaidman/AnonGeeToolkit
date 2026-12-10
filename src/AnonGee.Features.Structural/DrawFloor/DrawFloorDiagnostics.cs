using System.Globalization;
using System.IO;
using System.Text.Json;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Geometry2D;
using Autodesk.Revit.DB;

namespace AnonGee.Features.Structural.DrawFloor;

/// <summary>
/// Writes a JSON file describing the graph around a click that produced no slab, so a missing
/// region can be diagnosed without the model (Draw Floor's <c>EXPORT_JSON</c>, on by default).
/// </summary>
internal sealed class DrawFloorDiagnostics
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private readonly List<string> _files = [];

    /// <summary>Files written this run.</summary>
    public IReadOnlyList<string> Files => _files;

    /// <summary>Folder the files go to.</summary>
    public static string Folder => Path.GetTempPath();

    /// <summary>Writes a dump around (<paramref name="x"/>, <paramref name="y"/>); returns the path, or null when it failed (logged).</summary>
    public string? Write(View view, RegionScan scan, double x, double y, string note, IReadOnlyList<int>? chosen = null)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(scan);
        var payload = new
        {
            Tool = "Draw Floor",
            Note = note,
            View = new { view.Name, Id = view.Id.Value, DetailLevel = scan.Detail.ToString() },
            Settings = new
            {
                UseTemplates = true,
                RebuildArcs = true,
                SnapFt = view.Document.Application.ShortCurveTolerance,
                MinFaceAreaSqft = RegionMap.MinFaceArea,
            },
            Reader = new { scan.Elements, scan.ExactReads, scan.TemplateHits, scan.NoGeometry, ArcSources = scan.Map.Sources.ArcCount },
            Graph = RegionDump.Around(scan.Map, x, y, note, chosen),
        };

        var path = Path.Combine(Folder, string.Create(CultureInfo.InvariantCulture, $"anongee_drawfloor_{DateTime.Now:yyyyMMdd_HHmmss_fff}.json"));
        try
        {
            File.WriteAllText(path, JsonSerializer.Serialize(payload, Options));
            _files.Add(path);
            return path;
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or NotSupportedException)
        {
            FileLog.Error($"Draw Floor: diagnostic dump not written to {path}", ex);
            return null;
        }
    }
}
