namespace AnonGee.UI.Themes;

/// <summary>Which colour palette AnonGee windows use.</summary>
public enum ThemeVariant
{
    /// <summary>White surfaces on a light grey canvas. The default.</summary>
    Light,

    /// <summary>Revit's dark blue-grey.</summary>
    Dark,
}

/// <summary>
/// The palette in use. <see cref="Appearance.AppearanceService"/> sets it from the user's
/// setting and Revit's own theme; nothing else should.
/// </summary>
public static class AnonGeeTheme
{
    /// <summary>Token version (semver). Keep in step with tools/theme/build_palette.py.</summary>
    public const string TokensVersion = "3.0.0";

    private static ThemeVariant _variant = ThemeVariant.Light;

    /// <summary>Raised after <see cref="Variant"/> changed. Only for code that draws with brushes itself.</summary>
    public static event EventHandler? VariantChanged;

    /// <summary>The palette every AnonGee window shows. Setting it recolours open windows at once. UI thread only.</summary>
    public static ThemeVariant Variant
    {
        get => _variant;
        set
        {
            if (_variant != value)
            {
                _variant = value;
                ThemePart.ApplyVariant();
                VariantChanged?.Invoke(null, EventArgs.Empty);
            }
        }
    }
}
