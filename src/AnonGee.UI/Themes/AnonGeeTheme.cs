namespace AnonGee.UI.Themes;

/// <summary>Which colour palette the AnonGee theme loads.</summary>
public enum ThemeVariant
{
    /// <summary>Light grey canvas, white surfaces. The default.</summary>
    Light,

    /// <summary>Dark graphite canvas, for Revit's dark UI theme.</summary>
    Dark,
}

/// <summary>
/// Entry point for choosing the theme variant. Set <see cref="Variant"/> once at
/// add-in start-up, before the first AnonGee window opens, from Revit's own theme:
/// <code>
/// AnonGeeTheme.Variant = UIThemeManager.CurrentTheme == UITheme.Dark
///     ? ThemeVariant.Dark : ThemeVariant.Light;
/// </code>
/// AnonGee.UI does not reference the Revit API, so the App project makes that call.
/// </summary>
/// <remarks>
/// The theme dictionary is parsed once and shared by every window, and tool XAML
/// binds colours with <c>StaticResource</c>, so a variant chosen after the first
/// window has opened applies after Revit restarts. <see cref="RestartRequired"/>
/// tells the caller (for example a <c>ThemeChanged</c> handler) when that is the case.
/// </remarks>
public static class AnonGeeTheme
{
    /// <summary>Design system name, shown in About boxes and logs.</summary>
    public const string SystemName = "Blockwork Soft";

    /// <summary>Token version (semver). Keep in step with tools/theme/build_palette.py.</summary>
    public const string TokensVersion = "1.2.1";

    private static ThemeVariant _requested = ThemeVariant.Light;

    /// <summary>The variant the next theme load will use.</summary>
    public static ThemeVariant Variant
    {
        get => _requested;
        set => _requested = value;
    }

    /// <summary>The variant already loaded, or <c>null</c> before the first window.</summary>
    public static ThemeVariant? Loaded { get; internal set; }

    /// <summary>True when <see cref="Variant"/> differs from the palette already in use.</summary>
    public static bool RestartRequired => Loaded is { } loaded && loaded != _requested;
}
