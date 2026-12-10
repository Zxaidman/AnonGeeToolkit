using System.Diagnostics.CodeAnalysis;
using System.Windows;

namespace AnonGee.UI.Themes;

/// <summary>
/// One theme dictionary, loaded once per thread and variant and shared by everything that
/// merges it. Use it, never a plain <c>Source=</c>, to merge theme files:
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
/// Sharing keeps that cheap: each file is parsed once per thread and variant, however many
/// files merge it. The cache is per thread because styles and templates belong to the thread
/// that created them; in Revit everything runs on the one UI thread.
/// </para>
/// </remarks>
[SuppressMessage("Design", "CA1010", Justification = "A WPF ResourceDictionary; its collection shape is fixed by WPF.")]
public sealed class ThemePart : ResourceDictionary
{
    /// <summary>The parts, in dependency order (each may merge only parts above it).</summary>
    public static readonly IReadOnlyList<string> Parts =
        ["Palette", "Metrics", "Typography", "Controls", "Panels", "Icons", "Data", "Frame", "Theme"];

    [ThreadStatic]
    private static Dictionary<(string Part, ThemeVariant Variant), ResourceDictionary>? _cache;

    private string _part = string.Empty;

    /// <summary>
    /// Which part to merge: Palette (Colors.Light or Colors.Dark for <see cref="AnonGeeTheme.Variant"/>),
    /// Metrics, Typography, Controls, Panels, Icons, Data, Frame, or Theme (all of them).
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

    /// <summary>The shared dictionary for <paramref name="part"/> in the current variant.</summary>
    public static ResourceDictionary Load(string part)
    {
        ArgumentException.ThrowIfNullOrEmpty(part);
        PackScheme.EnsureRegistered(); // nested Source / font URIs inside the parts
        var variant = AnonGeeTheme.Variant;
        _cache ??= [];
        if (!_cache.TryGetValue((part, variant), out var dictionary))
        {
            var file = part switch
            {
                "Palette" => variant == ThemeVariant.Dark ? "Colors.Dark.xaml" : "Colors.Light.xaml",
                _ => part + ".xaml",
            };
            // LoadComponent reads the compiled BAML straight from this assembly. Unlike
            // Source = "pack://...", it does not depend on the pack:// scheme having been
            // registered by someone else first (a WPF Application, or earlier XAML), which is
            // not guaranteed inside Revit or a test host.
            var uri = new Uri($"/AnonGee.UI;component/Themes/{file}", UriKind.Relative);
            dictionary = Application.LoadComponent(uri) as ResourceDictionary
                ?? throw new InvalidOperationException($"Themes/{file} is not a ResourceDictionary.");
            _cache[(part, variant)] = dictionary;
            if (part == "Palette")
            {
                AnonGeeTheme.Loaded = variant;
            }
        }

        return dictionary;
    }
}
