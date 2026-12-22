using AnonGee.Core.Settings;
using AnonGee.UI.Themes;

namespace AnonGee.UI.Appearance;

/// <summary>
/// Decides whether AnonGee is light or dark, from the user's setting and Revit's own theme,
/// and applies it to every window at once. The only code that sets
/// <see cref="AnonGeeTheme.Variant"/>. UI thread only.
/// </summary>
public sealed class AppearanceService
{
    private const string SettingsKey = "Appearance";

    private readonly ISettingsStore _store;
    private bool _hostIsDark;
    private AppearanceMode _theme;

    /// <summary>Reads the saved setting and applies it.</summary>
    public AppearanceService(ISettingsStore store)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _theme = store.Load<AppearanceSettings>(SettingsKey).Theme;
        Apply();
    }

    /// <summary>The user's choice. Setting it saves it and recolours open windows.</summary>
    public AppearanceMode Theme
    {
        get => _theme;
        set
        {
            if (_theme != value)
            {
                _theme = value;
                _store.Save(SettingsKey, new AppearanceSettings { Theme = value });
                Apply();
            }
        }
    }

    /// <summary>Whether Revit's UI is dark. The App project sets it at start-up and when Revit's theme changes.</summary>
    public bool HostIsDark
    {
        get => _hostIsDark;
        set
        {
            _hostIsDark = value;
            Apply();
        }
    }

    private void Apply() => AnonGeeTheme.Variant = _theme switch
    {
        AppearanceMode.Light => ThemeVariant.Light,
        AppearanceMode.Dark => ThemeVariant.Dark,
        _ => _hostIsDark ? ThemeVariant.Dark : ThemeVariant.Light,
    };
}
