using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using AnonGee.Core.Diagnostics;

namespace AnonGee.Core.Rebar;

/// <summary>How a bar changed since the previous export.</summary>
public enum BarChange
{
    /// <summary>Unchanged.</summary>
    Same,

    /// <summary>Not in the previous export (highlighted green).</summary>
    New,

    /// <summary>In both, but its fingerprint differs (highlighted yellow).</summary>
    Changed,

    /// <summary>In the previous export, gone now (highlighted red).</summary>
    Deleted,
}

/// <summary>Counts of each kind of change.</summary>
/// <param name="New">New bars.</param>
/// <param name="Changed">Changed bars.</param>
/// <param name="Deleted">Deleted bars.</param>
/// <param name="Same">Unchanged bars.</param>
public sealed record RevisionSummary(int New, int Changed, int Deleted, int Same)
{
    /// <summary>Every compared bar.</summary>
    public int Total => New + Changed + Deleted + Same;
}

/// <summary>The result of comparing a schedule with the previous export.</summary>
/// <param name="Full">By full key (level|type|member|mark|element id): collision-proof, detects deletions.</param>
/// <param name="Simple">By "mark|member|level": what the workbook's row highlighting looks up.</param>
public sealed record RevisionComparison(IReadOnlyDictionary<string, BarChange> Full, IReadOnlyDictionary<string, BarChange> Simple)
{
    /// <summary>Counts by change kind (over <see cref="Full"/>).</summary>
    public RevisionSummary Summary => new(
        Full.Values.Count(c => c == BarChange.New),
        Full.Values.Count(c => c == BarChange.Changed),
        Full.Values.Count(c => c == BarChange.Deleted),
        Full.Values.Count(c => c == BarChange.Same));

    /// <summary>The change for a scheduled bar's workbook row, or null when not compared.</summary>
    public BarChange? ForRow(BarRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return Simple.TryGetValue(RevisionTracker.SimpleKey(record), out var change) ? change : null;
    }
}

/// <summary>
/// Saves and compares BBS exports. Each export writes a <c>.bbs_rev</c> JSON sidecar next to the
/// workbook; the next export loads the previous sidecar and compares fingerprints.
/// </summary>
/// <remarks>
/// Ported from <c>core/revision_tracker.py</c>; the sidecar format is unchanged, so sidecars
/// written by the pyRevit tool still load.
/// </remarks>
public static class RevisionTracker
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    /// <summary>The sidecar beside <paramref name="workbookPath"/>: same name, extension .bbs_rev.</summary>
    public static string SidecarPath(string workbookPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workbookPath);
        return Path.ChangeExtension(workbookPath, ".bbs_rev");
    }

    /// <summary>
    /// The full key: level|member type|member|mark|element id. The element id keeps it unique
    /// even when one mark appears in several members on a level.
    /// </summary>
    public static string FullKey(BarRecord r)
    {
        ArgumentNullException.ThrowIfNull(r);
        return string.Create(CultureInfo.InvariantCulture, $"{r.FloorLevel}|{r.MemberType}|{r.MemberName}|{r.BarMark}|{r.ElementId}");
    }

    /// <summary>The simple key: mark|member|level.</summary>
    public static string SimpleKey(BarRecord r)
    {
        ArgumentNullException.ThrowIfNull(r);
        return $"{r.BarMark}|{r.MemberName}|{r.FloorLevel}";
    }

    /// <summary>Builds the sidecar JSON for <paramref name="records"/>.</summary>
    public static string ToSidecarJson(IEnumerable<BarRecord> records, string standardShort, IReadOnlyDictionary<string, string>? metadata, DateTime exportDate)
    {
        ArgumentNullException.ThrowIfNull(records);
        var bars = new JsonObject();
        foreach (var r in records)
        {
            bars[FullKey(r)] = new JsonObject
            {
                ["hash"] = r.RevisionHash,
                ["diameter_mm"] = r.DiameterMm,
                ["cutting_length"] = r.CuttingLengthMm,
                ["no_of_bars"] = r.NumberOfBars,
                ["total_weight"] = r.TotalWeightKg,
                ["shape_code"] = r.ShapeCode,
            };
        }

        var meta = new JsonObject();
        foreach (var (key, value) in metadata ?? new Dictionary<string, string>())
        {
            meta[key] = value;
        }

        var root = new JsonObject
        {
            ["export_date"] = exportDate.ToString("yyyy-MM-ddTHH:mm:ss.ffffff", CultureInfo.InvariantCulture),
            ["standard"] = standardShort,
            ["metadata"] = meta,
            ["bars"] = bars,
        };
        return root.ToJsonString(Indented);
    }

    /// <summary>Writes the sidecar for an export to <paramref name="workbookPath"/>.</summary>
    public static void Save(IEnumerable<BarRecord> records, string workbookPath, string standardShort, IReadOnlyDictionary<string, string>? metadata = null) =>
        File.WriteAllText(SidecarPath(workbookPath), ToSidecarJson(records, standardShort, metadata, DateTime.Now));

    /// <summary>
    /// The fingerprints from the sidecar beside <paramref name="previousWorkbookPath"/>
    /// (full key → hash), or null when there is no readable sidecar.
    /// </summary>
    public static IReadOnlyDictionary<string, string>? LoadPrevious(string previousWorkbookPath)
    {
        if (string.IsNullOrWhiteSpace(previousWorkbookPath))
        {
            return null;
        }

        var sidecar = SidecarPath(previousWorkbookPath);
        if (!File.Exists(sidecar))
        {
            return null;
        }

        try
        {
            return ParseSidecar(File.ReadAllText(sidecar));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            FileLog.Error($"BBS revision sidecar unreadable: {sidecar}", ex);
            return null;
        }
    }

    /// <summary>Reads the "bars" section of sidecar JSON: full key → hash.</summary>
    /// <exception cref="JsonException">The text is not JSON.</exception>
    public static IReadOnlyDictionary<string, string> ParseSidecar(string json)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (JsonNode.Parse(json) is JsonObject root && root["bars"] is JsonObject bars)
        {
            foreach (var (key, value) in bars)
            {
                var hash = value is JsonObject bar && bar["hash"] is JsonValue h && h.TryGetValue<string>(out var s) ? s : string.Empty;
                result[key] = hash;
            }
        }

        return result;
    }

    /// <summary>
    /// Compares <paramref name="current"/> with the previous export's fingerprints. With no
    /// previous export every bar is new.
    /// </summary>
    public static RevisionComparison Compare(IReadOnlyCollection<BarRecord> current, IReadOnlyDictionary<string, string>? previous)
    {
        ArgumentNullException.ThrowIfNull(current);
        var full = new Dictionary<string, BarChange>(StringComparer.Ordinal);
        var simple = new Dictionary<string, BarChange>(StringComparer.Ordinal);
        previous ??= new Dictionary<string, string>();

        foreach (var r in current)
        {
            var fullKey = FullKey(r);
            var state = !previous.TryGetValue(fullKey, out var oldHash) ? BarChange.New
                : oldHash != r.RevisionHash ? BarChange.Changed
                : BarChange.Same;
            full[fullKey] = state;

            // Several bars can share a simple key; any change wins over "same".
            var simpleKey = SimpleKey(r);
            if (!simple.ContainsKey(simpleKey) || state != BarChange.Same)
            {
                simple[simpleKey] = state;
            }
        }

        foreach (var key in previous.Keys)
        {
            if (full.ContainsKey(key))
            {
                continue;
            }

            full[key] = BarChange.Deleted;
            var parts = key.Split('|');
            if (parts.Length >= 4)
            {
                simple[$"{parts[3]}|{parts[2]}|{parts[0]}"] = BarChange.Deleted;
            }
        }

        return new RevisionComparison(full, simple);
    }
}
