using System.Diagnostics.CodeAnalysis;
using System.Windows;

namespace AnonGee.UI.Themes;

/// <summary>
/// One theme dictionary, loaded once per thread and shared by everything that merges it. Use it, never a plain <c>Source=</c>, to merge theme files:
/// <code>&lt;themes:ThemePart Part="Controls"/&gt;</code>
/// </summary>
/// <remarks>
/// <para>
/// Why every theme file merges the parts it uses: a <c>StaticResource</c> inside a dictionary
/// loaded by <c>Source</c> can only see that dictionary and the dictionaries <em>it</em> merges,
/// not its siblings in Theme.xaml. With no WPF <c>Application</c> in Revit there is no
/// application-level fallback either, so a style that used a sibling's brush resolved to
/// <c>DependencyProperty.UnsetValue</c> ("'{DependencyProperty.UnsetValue}' is not a valid
/// value for property 'Background'") the moment a window opened.
/// </para>
/// <para>
/// Sharing keeps that cheap: each file is parsed once per thread, however many files
/// merge it. The cache is per thread because styles and templates belong to the thread
/// that created them; in Revit everything runs on the one UI thread.
/// </para>
/// <para>
/// Sharing also makes light and dark switchable while windows are open. "Palette" is one
/// dictionary that holds one of the two colour files. <see cref="ApplyVariant"/> replaces that
/// file, WPF tells every window that merges it, and each <c>DynamicResource</c> brush updates.
/// </para>
/// </remarks>
[SuppressMessage("Design", "CA1010", Justification = "A WPF ResourceDictionary; its collection shape is fixed by WPF.")]
public sealed class ThemePart : ResourceDictionary
{
    /// <summary>The parts, in dependency order (each may merge only parts above it).</summary>
    public static readonly IReadOnlyList<string> Parts =
        ["Palette", "Metrics", "Typography", "Controls", "Panels", "Data", "Frame", "Theme"];

    [ThreadStatic]
    private static Dictionary<string, ResourceDictionary>? _cache;

    private string _part = string.Empty;

    /// <summary>
    /// Which part to merge: Palette (the colours of <see cref="AnonGeeTheme.Variant"/>),
    /// Metrics, Typography, Controls, Panels, Data, Frame, or Theme (all of them).
    /// </summary>
    public string Part
    {
        get => _part;
        set
        {
            if (!Parts.Contains(value, StringComparer.Ordinal))
            {
                throw new ArgumentException($"Unknown theme part \"{value}\". Known parts: {string.Join(", ", Parts)}.", nameof(value));
            }

            _part = value;
            MergedDictionaries.Clear();
            MergedDictionaries.Add(Load(value));
        }
    }

    /// <summary>The shared dictionary for <paramref name="part"/>.</summary>
    public static ResourceDictionary Load(string part)
    {
        ArgumentException.ThrowIfNullOrEmpty(part);
        _cache ??= new Dictionary<string, ResourceDictionary>(StringComparer.Ordinal);
        if (!_cache.TryGetValue(part, out var dictionary))
        {
            dictionary = part == "Palette" ? new ResourceDictionary { MergedDictionaries = { ReadColors() } } : Read(part);
            _cache[part] = dictionary;
        }

        return dictionary;
    }

    /// <summary>Puts the colours of <see cref="AnonGeeTheme.Variant"/> into every open window of this thread.</summary>
    internal static void ApplyVariant()
    {
        if (_cache is not null && _cache.TryGetValue("Palette", out var palette))
        {
            palette.MergedDictionaries[0] = ReadColors();
        }
    }

    private static ResourceDictionary ReadColors() =>
        Read(AnonGeeTheme.Variant == ThemeVariant.Dark ? "Colors.Dark" : "Colors.Light");

    // LoadComponent reads the compiled BAML straight from this assembly. Unlike
    // Source = "pack://...", it does not depend on the pack:// scheme having been
    // registered by someone else first (a WPF Application, or earlier XAML), which is
    // not guaranteed inside Revit or a test host.
    private static ResourceDictionary Read(string file)
    {
        PackScheme.EnsureRegistered(); // nested URIs inside the parts
        var uri = new Uri($"/AnonGee.UI;component/Themes/{file}.xaml", UriKind.Relative);
        return Application.LoadComponent(uri) as ResourceDictionary
            ?? throw new InvalidOperationException($"Themes/{file}.xaml is not a ResourceDictionary.");
    }
}
