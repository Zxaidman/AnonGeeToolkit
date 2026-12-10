using System.Text.Json;
using AnonGee.Core.Diagnostics;

namespace AnonGee.Core.Settings;

/// <summary>Remembers a tool's last inputs between sessions (pyRevit's <c>script.get_config</c>).</summary>
public interface ISettingsStore
{
    /// <summary>Loads the settings saved under <paramref name="key"/>, or a new <typeparamref name="T"/>.</summary>
    T Load<T>(string key)
        where T : class, new();

    /// <summary>Saves <paramref name="settings"/> under <paramref name="key"/>. Never throws: a failed save is logged.</summary>
    void Save<T>(string key, T settings)
        where T : class;
}

/// <summary>
/// <see cref="ISettingsStore"/> as one JSON file per tool in
/// <c>%APPDATA%\AnonGee\settings</c> (roams with the Windows profile, unlike logs).
/// </summary>
/// <remarks>
/// A corrupt or unreadable file is logged and replaced by defaults, so a bad file never
/// stops a tool from opening. Keys are file names: letters, digits, '.', '-' and '_'.
/// </remarks>
public sealed class JsonSettingsStore : ISettingsStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    /// <summary>Creates a store in <paramref name="directory"/>, or the default folder.</summary>
    public JsonSettingsStore(string? directory = null) =>
        Directory = directory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AnonGee", "settings");

    /// <summary>Folder holding the files.</summary>
    public string Directory { get; }

    /// <inheritdoc />
    public T Load<T>(string key)
        where T : class, new()
    {
        var path = PathFor(key);
        try
        {
            if (File.Exists(path))
            {
                return JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options) ?? new T();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            FileLog.Error($"Settings {key} unreadable; using defaults", ex);
        }

        return new T();
    }

    /// <inheritdoc />
    public void Save<T>(string key, T settings)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(settings);
        var path = PathFor(key);
        try
        {
            System.IO.Directory.CreateDirectory(Directory);
            var temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(settings, Options));
            File.Move(temp, path, overwrite: true); // Atomic replace: a crash never leaves half a file.
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            FileLog.Error($"Settings {key} not saved", ex);
        }
    }

    private string PathFor(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if (key.Any(c => !(char.IsLetterOrDigit(c) || c is '.' or '-' or '_')))
        {
            throw new ArgumentException($"Settings key \"{key}\" may only use letters, digits, '.', '-' and '_'.", nameof(key));
        }

        return Path.Combine(Directory, key + ".json");
    }
}
