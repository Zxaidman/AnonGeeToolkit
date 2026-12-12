using System.IO;
using System.Text.Json;
using System.Windows;
using AnonGee.Core.Diagnostics;

namespace AnonGee.UI.Windows;

/// <summary>
/// Remembers where each tool window was last closed (size and position), so it opens there
/// next time instead of at the default size in the middle of Revit. One small JSON file per
/// user; a missing or broken file just means default placement.
/// </summary>
/// <remarks>
/// Keyed by window class, so every tool has its own place. A saved place is used only if it
/// is still on a screen and at least the window's minimum size; otherwise the default wins.
/// </remarks>
public static class WindowPlacement
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AnonGee", "window-placement.json");

    private static Dictionary<string, Rect>? _cache;

    /// <summary>The saved bounds of <paramref name="key"/>, if any and still on screen.</summary>
    /// <param name="key">The window's key, normally its class name.</param>
    /// <param name="screen">The area the window must stay inside (the virtual screen).</param>
    /// <param name="minimum">The smallest size the window allows.</param>
    public static Rect? Restore(string key, Rect screen, Size minimum)
    {
        if (!Load().TryGetValue(key, out var saved))
        {
            return null;
        }

        return Fits(saved, screen, minimum) ? saved : null;
    }

    /// <summary>Saves <paramref name="bounds"/> for <paramref name="key"/>. Never throws.</summary>
    public static void Save(string key, Rect bounds)
    {
        if (bounds.IsEmpty || bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        var all = Load();
        all[key] = bounds;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            var plain = all.ToDictionary(p => p.Key, p => new[] { p.Value.X, p.Value.Y, p.Value.Width, p.Value.Height });
            File.WriteAllText(FilePath, JsonSerializer.Serialize(plain));
        }
#pragma warning disable CA1031 // Placement is a convenience: never fail a tool over it.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error("Could not save window placement", ex);
        }
    }

    /// <summary>
    /// True when <paramref name="bounds"/> is at least <paramref name="minimum"/> and its title
    /// bar is on <paramref name="screen"/> (so the user can always grab and move it).
    /// </summary>
    public static bool Fits(Rect bounds, Rect screen, Size minimum)
    {
        if (bounds.Width < minimum.Width || bounds.Height < minimum.Height)
        {
            return false;
        }

        if (bounds.Width > screen.Width || bounds.Height > screen.Height)
        {
            return false;
        }

        var titleBar = new Rect(bounds.X, bounds.Y, bounds.Width, 40);
        titleBar.Intersect(screen);
        return !titleBar.IsEmpty && titleBar.Width >= 120 && titleBar.Height >= 20;
    }

    private static Dictionary<string, Rect> Load()
    {
        if (_cache is not null)
        {
            return _cache;
        }

        _cache = [];
        try
        {
            if (File.Exists(FilePath))
            {
                var plain = JsonSerializer.Deserialize<Dictionary<string, double[]>>(File.ReadAllText(FilePath)) ?? [];
                foreach (var (key, v) in plain.Where(p => p.Value is { Length: 4 }))
                {
                    _cache[key] = new Rect(v[0], v[1], v[2], v[3]);
                }
            }
        }
#pragma warning disable CA1031 // A broken file means default placement.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error("Could not read window placement", ex);
        }

        return _cache;
    }
}
