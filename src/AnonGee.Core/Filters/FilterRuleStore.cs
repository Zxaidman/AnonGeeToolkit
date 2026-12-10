using System.Reflection;
using System.Text.Json.Nodes;
using AnonGee.Core.Diagnostics;

namespace AnonGee.Core.Filters;

/// <summary>The three places a rule can live.</summary>
public static class RuleSource
{
    /// <summary>This workstation (the default; always exists).</summary>
    public const string Machine = "machine";

    /// <summary>Beside the model, in an AnonGee folder; travels with the model.</summary>
    public const string Project = "project";

    /// <summary>One file the whole office points at, usually on a network share.</summary>
    public const string Shared = "shared";
}

/// <summary>The outcome of a write: ok, or the sentences saying which store failed and why.</summary>
/// <param name="Problems">Empty when everything was written.</param>
public sealed record StoreWriteResult(IReadOnlyList<string> Problems)
{
    /// <summary>True when everything was written.</summary>
    public bool Ok => Problems.Count == 0;
}

/// <summary>
/// Where saved Filter View rules live, and the reading and writing of them.
/// </summary>
/// <remarks>
/// Ported from <c>lib/anongee_filterrules/store.py</c>, with the same files, so rules saved by
/// the pyRevit tool appear in this one:
/// <list type="bullet">
/// <item>machine: <c>%APPDATA%\Zxaidman\AnonGee\BIM-Toolkit\filter_view_rules.json</c> (override with
/// <c>ANONGEE_PREFS_DIR</c>);</item>
/// <item>project: <c>&lt;model folder&gt;\AnonGee\filter_view_rules.json</c>. A JSON file beside the
/// model rather than Extensible Storage on principle: writing Extensible Storage modifies the
/// model, and this tool writes nothing to the project. One file per folder, because a job is a
/// folder holding ARC, STR and MEP;</item>
/// <item>shared: a file the user points at, remembered in <c>filter_view_settings.json</c>.</item>
/// </list>
/// There is no precedence: every store is shown, each rule marked with where it came from.
/// Nothing here can fail a run: an unreadable or half-written file reads as no rules, and a
/// failed save says so in its result instead of throwing.
/// </remarks>
public sealed class FilterRuleStore
{
    /// <summary>The rules file name in every store.</summary>
    public const string FileName = "filter_view_rules.json";

    /// <summary>The folder a project store lives in, beside the model.</summary>
    public const string ProjectDirectoryName = "AnonGee";

    /// <summary>This workstation's preferences file, beside the machine rules.</summary>
    public const string SettingsName = "filter_view_settings.json";

    /// <summary>Environment variable that moves every store (what makes this testable).</summary>
    public const string EnvironmentOverride = "ANONGEE_PREFS_DIR";

    /// <summary>Creates a store whose machine files live in <paramref name="machineDirectory"/> (default: <see cref="DefaultMachineDirectory"/>).</summary>
    public FilterRuleStore(string? machineDirectory = null, string? version = null)
    {
        MachineDirectory = machineDirectory ?? DefaultMachineDirectory();
        Version = version
            ?? typeof(FilterRuleStore).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? "unknown";
    }

    /// <summary>Folder of the machine rules and the settings file.</summary>
    public string MachineDirectory { get; }

    /// <summary>The build recorded in every file written, for support.</summary>
    public string Version { get; }

    /// <summary>The machine rules file.</summary>
    public string MachinePath => Path.Combine(MachineDirectory, FileName);

    /// <summary>The preferences file.</summary>
    public string SettingsPath => Path.Combine(MachineDirectory, SettingsName);

    /// <summary>The machine folder: the override, else %APPDATA%\Zxaidman\AnonGee\BIM-Toolkit, else ~/.anongee.</summary>
    public static string DefaultMachineDirectory()
    {
        var overridden = Environment.GetEnvironmentVariable(EnvironmentOverride);
        if (!string.IsNullOrEmpty(overridden))
        {
            return overridden;
        }

        var appData = Environment.GetEnvironmentVariable("APPDATA");
        return !string.IsNullOrEmpty(appData)
            ? Path.Combine(appData, "Zxaidman", "AnonGee", "BIM-Toolkit")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".anongee");
    }

    /// <summary>
    /// The project store for the model at <paramref name="modelPath"/>, or null for a model that
    /// has never been saved (no folder to put anything in; the ordinary case for a new project).
    /// Both separators are understood, so a Windows path works on any machine.
    /// </summary>
    /// <remarks>Pass <c>Document.PathName</c>; for a workshared local that is the local file, as in the Python tool.</remarks>
    public static string? ProjectPath(string? modelPath)
    {
        var body = (modelPath ?? string.Empty).Trim();
        var cut = Math.Max(body.LastIndexOf('/'), body.LastIndexOf('\\'));
        if (cut <= 0)
        {
            return null;
        }

        var folder = body[..cut];
        var separator = body[cut];
        return string.Join(separator, folder, ProjectDirectoryName, FileName);
    }

    /// <summary>
    /// Which store a rule actually goes to. A project or shared store that does not exist (model
    /// never saved, no shared file chosen) is downgraded to the machine store, which always exists.
    /// </summary>
    public static string Destination(string? wanted, bool projectAvailable, bool sharedAvailable = false) => wanted switch
    {
        RuleSource.Project when projectAvailable => RuleSource.Project,
        RuleSource.Shared when sharedAvailable => RuleSource.Shared,
        _ => RuleSource.Machine,
    };

    /// <summary>The rules of <paramref name="rules"/> split by where each will be written, in set order.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<FilterRule>> Partition(
        IEnumerable<FilterRule> rules, bool projectAvailable = true, bool sharedAvailable = true)
    {
        ArgumentNullException.ThrowIfNull(rules);
        var split = new Dictionary<string, List<FilterRule>>(StringComparer.Ordinal)
        {
            [RuleSource.Machine] = [],
            [RuleSource.Project] = [],
            [RuleSource.Shared] = [],
        };
        foreach (var rule in rules)
        {
            split[Destination(rule.Source, projectAvailable, sharedAvailable)].Add(rule);
        }

        return split.ToDictionary(p => p.Key, p => (IReadOnlyList<FilterRule>)p.Value, StringComparer.Ordinal);
    }

    /// <summary>The rules in <paramref name="path"/>, each stamped with <paramref name="source"/>. Never throws.</summary>
    public static FilterRuleSet Load(string? path, string source = "") =>
        FilterRuleJson.SetFromJson(ReadJson(path)?["rules"], source);

    /// <summary>
    /// Every store, machine first, each rule marked with where it came from. The same name in two
    /// stores gives two rules: different rules that happen to share a label.
    /// </summary>
    public FilterRuleSet LoadAll(string? project = null, string? shared = null)
    {
        var built = Load(MachinePath, RuleSource.Machine).ToList();
        if (!string.IsNullOrEmpty(project))
        {
            built.AddRange(Load(project, RuleSource.Project));
        }

        if (!string.IsNullOrEmpty(shared))
        {
            built.AddRange(Load(shared, RuleSource.Shared));
        }

        return new FilterRuleSet(built);
    }

    /// <summary>
    /// Writes <paramref name="rules"/> to <paramref name="path"/> through a temp file, so a
    /// failed save costs the new rule rather than every old one.
    /// </summary>
    /// <returns>Null on success, else why it failed.</returns>
    public string? Save(IEnumerable<FilterRule> rules, string path)
    {
        try
        {
            AtomicWrite(path, FilterRuleJson.FileText(rules, Version));
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            FileLog.Error($"Filter View rules not saved to {path}", ex);
            return $"{path}: {ex.Message}";
        }
    }

    /// <summary>
    /// Writes every rule to the store it belongs to. A move between stores is a write to both:
    /// added to one, gone from the other.
    /// </summary>
    /// <remarks>
    /// The project and shared files are written when they have rules or already exist (so
    /// emptying one actually empties it), and not otherwise: a model whose owner never used the
    /// project store does not get an empty AnonGee folder dropped beside it.
    /// </remarks>
    public StoreWriteResult SaveAll(IEnumerable<FilterRule> rules, string? project = null, string? shared = null)
    {
        var split = Partition(rules, !string.IsNullOrEmpty(project), !string.IsNullOrEmpty(shared));
        var problems = new List<string>();
        if (Save(split[RuleSource.Machine], MachinePath) is { } machineError)
        {
            problems.Add(Why("the workstation store", machineError, string.Empty));
        }

        if (!string.IsNullOrEmpty(project) && (split[RuleSource.Project].Count > 0 || File.Exists(project))
            && Save(split[RuleSource.Project], project) is { } projectError)
        {
            problems.Add(Why("the project store", projectError, "The model's folder is read-only, or somebody else has the file open."));
        }

        // The one store somebody else may be reading at this moment. The write is atomic like
        // the others: a colleague mid-read sees the old file whole or the new file whole.
        if (!string.IsNullOrEmpty(shared) && (split[RuleSource.Shared].Count > 0 || File.Exists(shared))
            && Save(split[RuleSource.Shared], shared) is { } sharedError)
        {
            problems.Add(Why("the shared store", sharedError, "It is usually a network share that is down or read-only."));
        }

        return new StoreWriteResult(problems);
    }

    /// <summary>Writes a rule set for somebody else. An exported set IS a store file (and carries no source).</summary>
    /// <returns>Null on success, else why it failed.</returns>
    public string? Export(IEnumerable<FilterRule> rules, string path) => Save(rules, path);

    /// <summary>The rules in <paramref name="path"/>, or a sentence saying why the file cannot be used.</summary>
    public static (FilterRuleSet? Rules, string Problem) Import(string path)
    {
        var data = ReadJson(path);
        if (data is null)
        {
            return (null, $"{path} could not be read. It is missing, locked, or not a rules file at all.");
        }

        if (data["rules"] is not JsonArray)
        {
            return (null, $"{path} is readable but has no rules in it. A rules file has a \"rules\" list at the top level.");
        }

        var built = FilterRuleJson.SetFromJson(data["rules"]);
        return built.Count == 0 ? (null, $"{path} holds no rules.") : (built, string.Empty);
    }

    /// <summary>The shared rules file this workstation is pointed at, or null (the ordinary state). Not checked for existence.</summary>
    public string? SharedPath() =>
        ReadSettings()["shared_path"] is JsonValue v && v.TryGetValue<string>(out var path) && !string.IsNullOrWhiteSpace(path) ? path : null;

    /// <summary>Points this workstation at <paramref name="path"/>, or forgets it with null.</summary>
    /// <returns>Null on success, else why it failed.</returns>
    public string? SetSharedPath(string? path) => UpdateSettings(data =>
    {
        if (string.IsNullOrEmpty(path))
        {
            data.Remove("shared_path");
        }
        else
        {
            data["shared_path"] = path;
        }
    });

    /// <summary>
    /// The prefix for created view filters, or null until somebody has chosen (use the default).
    /// "" is a real answer and means no prefix.
    /// </summary>
    public string? FilterPrefix()
    {
        var data = ReadSettings();
        if (!data.ContainsKey("filter_prefix"))
        {
            return null;
        }

        return data["filter_prefix"] is JsonValue v && v.TryGetValue<string>(out var prefix) ? prefix : string.Empty;
    }

    /// <summary>Remembers the filter prefix; null forgets it and the default comes back.</summary>
    /// <returns>Null on success, else why it failed.</returns>
    public string? SetFilterPrefix(string? prefix) => UpdateSettings(data =>
    {
        if (prefix is null)
        {
            data.Remove("filter_prefix");
        }
        else
        {
            data["filter_prefix"] = prefix;
        }
    });

    private JsonObject ReadSettings() => ReadJson(SettingsPath) ?? [];

    private string? UpdateSettings(Action<JsonObject> change)
    {
        var data = ReadSettings();
        change(data);
        var sorted = new JsonObject();
        foreach (var key in data.Select(p => p.Key).OrderBy(k => k, StringComparer.Ordinal).ToList())
        {
            var node = data[key];
            data.Remove(key);
            sorted[key] = node;
        }

        try
        {
            AtomicWrite(SettingsPath, sorted.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            FileLog.Error("Filter View settings not saved", ex);
            return $"{SettingsPath}: {ex.Message}";
        }
    }

    // Deliberately catches everything a file system and a parser can do: missing, a directory,
    // no permission, half-written, empty, the wrong shape. Each means the same thing: nothing.
    private static JsonObject? ReadJson(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        try
        {
            return File.Exists(path) ? FilterRuleJson.ParseObject(File.ReadAllText(path)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            FileLog.Info($"Filter View rules unreadable at {path}: {ex.Message}");
            return null;
        }
    }

    // A temp file in the same folder (a rename is only atomic within one file system), then a
    // replace, so a reader never sees half a file.
    private static void AtomicWrite(string path, string text)
    {
        var folder = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(folder))
        {
            Directory.CreateDirectory(folder);
        }

        var temporary = path + ".tmp";
        try
        {
            File.WriteAllText(temporary, text);
            File.Move(temporary, path, overwrite: true);
        }
        catch
        {
            TryDelete(temporary);
            throw;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            FileLog.Info($"Could not remove {path}: {ex.Message}");
        }
    }

    // The store, the cause, and what it usually is: the reader needs to know which of three
    // files failed before anything else is useful.
    private static string Why(string which, string cause, string hint)
    {
        var said = $"{which} would not write: {cause}";
        return hint.Length > 0 ? $"{said}. {hint}" : $"{said}.";
    }
}
