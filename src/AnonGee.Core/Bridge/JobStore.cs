using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using AnonGee.Core.Diagnostics;

namespace AnonGee.Core.Bridge;

/// <summary>Where one job got to, for a listing.</summary>
/// <param name="JobId">The job.</param>
/// <param name="Status">queued, running, or the result's status.</param>
/// <param name="Command">The command, once a result says it.</param>
/// <param name="Summary">The result's summary, flattened to text.</param>
public sealed record JobListing(string JobId, string Status, string Command, IReadOnlyDictionary<string, string> Summary);

/// <summary>
/// The whole transport: two folders and a naming rule.
/// <code>
/// &lt;home&gt;/outbox/&lt;jobId&gt;.job.json      written by whoever asks
///               &lt;jobId&gt;.running.json  claimed, being worked on
///         inbox/&lt;jobId&gt;.result.json   the answer, canonical
///               &lt;jobId&gt;.result.tsv    the same answer, for a macro
/// </code>
/// </summary>
/// <remarks>
/// <para>Ported from <c>bridge/jobs.py</c>. Every file is written aside and renamed into place,
/// so a poller never reads half a file. Claiming is a rename, atomic on one file system, so two
/// Revit sessions watching one folder produce one winner per job.</para>
/// <para>The pyRevit HTTP route writes jobs by these same rules, which is what lets a job queued
/// by pyRevit be run by this add-in and the reverse.</para>
/// </remarks>
public sealed class JobStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly UTF8Encoding Utf8 = new(false);

    /// <summary>Creates a store rooted at <paramref name="root"/> (see <see cref="BridgePaths.Home"/>).</summary>
    public JobStore(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        Root = root;
    }

    /// <summary>The bridge home.</summary>
    public string Root { get; }

    /// <summary>The outbox folder.</summary>
    public string Outbox => BridgePaths.Outbox(Root);

    /// <summary>The inbox folder.</summary>
    public string Inbox => BridgePaths.Inbox(Root);

    /// <summary>Creates the home and both folders. Returns the root.</summary>
    public string Ensure()
    {
        Directory.CreateDirectory(Outbox);
        Directory.CreateDirectory(Inbox);
        return Root;
    }

    /// <summary>Where a job's TSV answer will be.</summary>
    public string ResultTsvPath(string jobId) => Path.Combine(Inbox, jobId + BridgeContract.TsvSuffix);

    /// <summary>Where a job's JSON answer will be.</summary>
    public string ResultJsonPath(string jobId) => Path.Combine(Inbox, jobId + BridgeContract.ResultSuffix);

    /// <summary>Writes a job into the outbox, published by a rename. Returns its path.</summary>
    public string WriteJob(JsonObject envelope)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        Ensure();
        var id = BridgeEnvelope.Text(envelope, "jobId");
        if (id.Length == 0 || id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            throw new ArgumentException($"'{id}' cannot name a job file.", nameof(envelope));
        }

        var final = Path.Combine(Outbox, id + BridgeContract.JobSuffix);
        Publish(final, envelope.ToJsonString(JsonOptions), Utf8);
        return final;
    }

    /// <summary>Pending jobs, oldest id first (ids start with a timestamp).</summary>
    public IReadOnlyList<(string JobId, string Path)> Pending()
    {
        if (!Directory.Exists(Outbox))
        {
            return [];
        }

        return Directory.EnumerateFiles(Outbox, "*" + BridgeContract.JobSuffix)
            .Select(p => (Name: Path.GetFileName(p), Path: p))
            .Where(p => p.Name.EndsWith(BridgeContract.JobSuffix, StringComparison.Ordinal))
            .OrderBy(p => p.Name, StringComparer.Ordinal)
            .Select(p => (p.Name[..^BridgeContract.JobSuffix.Length], p.Path))
            .ToList();
    }

    /// <summary>Takes a job so nothing else can. Returns the claimed path, or null when another listener won.</summary>
    public static string? Claim(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (!path.EndsWith(BridgeContract.JobSuffix, StringComparison.Ordinal))
        {
            return null;
        }

        var running = path[..^BridgeContract.JobSuffix.Length] + BridgeContract.RunningSuffix;
        try
        {
            File.Move(path, running);
            return running;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>A job or result file as an object, or null when it will not read.</summary>
    public static JsonObject? Read(string path)
    {
        try
        {
            return JsonNode.Parse(File.ReadAllText(path, Utf8)) as JsonObject;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            FileLog.Info($"Bridge: could not read {path}: {ex.Message}");
            return null;
        }
    }

    /// <summary>Writes both forms of the answer. Returns (json path, tsv path).</summary>
    public (string Json, string Tsv) WriteResult(BridgeResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        Ensure();
        var id = result.JobId.Length > 0 && result.JobId.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 ? result.JobId : "unknown";
        var json = ResultJsonPath(id);
        var tsv = ResultTsvPath(id);
        Publish(json, result.ToJson(), Utf8);
        // The macro reads the TSV with Input$, in the ANSI code page: so it is ASCII, already
        // transliterated by BridgeResult.Flat.
        Publish(tsv, result.ToTsv(), Encoding.ASCII);
        return (json, tsv);
    }

    /// <summary>The answer to one job, or null when it has not been written.</summary>
    public JsonObject? ReadResult(string jobId) => File.Exists(ResultJsonPath(jobId)) ? Read(ResultJsonPath(jobId)) : null;

    /// <summary>Removes a claimed job once its answer is written. Never throws.</summary>
    public static void Finish(string? runningPath)
    {
        try
        {
            if (!string.IsNullOrEmpty(runningPath) && File.Exists(runningPath))
            {
                File.Delete(runningPath);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            FileLog.Info($"Bridge: could not remove {runningPath}: {ex.Message}");
        }
    }

    /// <summary>The last few jobs and where each got to, newest first.</summary>
    public IReadOnlyList<JobListing> Recent(int limit = 20)
    {
        var seen = new Dictionary<string, JobListing>(StringComparer.Ordinal);
        if (Directory.Exists(Outbox))
        {
            foreach (var name in Directory.EnumerateFiles(Outbox).Select(Path.GetFileName).OfType<string>())
            {
                foreach (var (suffix, status) in new[] { (BridgeContract.JobSuffix, BridgeContract.StatusQueued), (BridgeContract.RunningSuffix, BridgeContract.StatusRunning) })
                {
                    if (name.EndsWith(suffix, StringComparison.Ordinal))
                    {
                        var id = name[..^suffix.Length];
                        seen[id] = new JobListing(id, status, string.Empty, new Dictionary<string, string>());
                    }
                }
            }
        }

        if (Directory.Exists(Inbox))
        {
            foreach (var path in Directory.EnumerateFiles(Inbox, "*" + BridgeContract.ResultSuffix))
            {
                var name = Path.GetFileName(path);
                if (!name.EndsWith(BridgeContract.ResultSuffix, StringComparison.Ordinal))
                {
                    continue;
                }

                var id = name[..^BridgeContract.ResultSuffix.Length];
                var found = Read(path);
                var summary = new SortedDictionary<string, string>(StringComparer.Ordinal);
                if (found?["summary"] is JsonObject map)
                {
                    foreach (var (key, value) in map)
                    {
                        summary[key] = value is JsonValue v && v.TryGetValue<string>(out var text) ? text : value?.ToJsonString() ?? string.Empty;
                    }
                }

                seen[id] = new JobListing(id, BridgeEnvelope.Text(found, "status"), BridgeEnvelope.Text(found, "command"), summary);
            }
        }

        return seen.Values.OrderByDescending(j => j.JobId, StringComparer.Ordinal).Take(Math.Max(0, limit)).ToList();
    }

    /// <summary>The listing as a JSON array, the shape <c>GET /jobs</c> answers with.</summary>
    public static JsonArray ToJson(IEnumerable<JobListing> jobs)
    {
        ArgumentNullException.ThrowIfNull(jobs);
        var array = new JsonArray();
        foreach (var job in jobs)
        {
            var summary = new JsonObject();
            foreach (var (key, value) in job.Summary)
            {
                summary[key] = value;
            }

            array.Add(new JsonObject { ["jobId"] = job.JobId, ["status"] = job.Status, ["command"] = job.Command, ["summary"] = summary });
        }

        return array;
    }

    /// <summary>Writes aside, then renames into place, replacing what was there.</summary>
    private static void Publish(string path, string text, Encoding encoding)
    {
        var partial = path + BridgeContract.PartialSuffix;
        File.WriteAllText(partial, text.ReplaceLineEndings("\n"), encoding);
        File.Move(partial, path, overwrite: true);
    }
}
