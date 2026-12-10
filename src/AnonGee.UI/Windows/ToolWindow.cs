using System.Windows;
using System.Windows.Media;

namespace AnonGee.UI.Windows;

/// <summary>
/// Base class for every AnonGee window: loads the theme and sets the shared window defaults,
/// so tool XAML holds only its own content.
/// </summary>
/// <remarks>
/// Use as the XAML root: <c>&lt;win:ToolWindow x:Class="..." xmlns:win="clr-namespace:AnonGee.UI.Windows;assembly=AnonGee.UI"&gt;</c>.
/// The theme is merged into the window's own resources because Revit has no WPF
/// <c>Application</c> object to hold application-wide resources.
/// </remarks>
public class ToolWindow : Window
{
    /// <summary>Pack URI of the shared theme.</summary>
    public static readonly Uri ThemeUri = new("pack://application:,,,/AnonGee.UI;component/Themes/Theme.xaml", UriKind.Absolute);

    private static ResourceDictionary? _theme;

    /// <summary>Applies the theme and defaults. Derived windows call <c>InitializeComponent</c> after this.</summary>
    public ToolWindow()
    {
        Resources.MergedDictionaries.Add(Theme);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        MinWidth = 360;
        MinHeight = 240;
    }

    /// <summary>
    /// The theme dictionary, parsed once and shared by every window (all windows live on
    /// Revit's single UI thread, so sharing is safe and saves re-parsing per window).
    /// Re-parsed when <see cref="Themes.AnonGeeTheme.Variant"/> changes, so windows opened
    /// after Revit switches light/dark use the new palette; open windows keep theirs.
    /// </summary>
    public static ResourceDictionary Theme
    {
        get
        {
            if (_theme is null || Themes.AnonGeeTheme.RestartRequired)
            {
                _theme = new ResourceDictionary { Source = ThemeUri };
            }

            return _theme;
        }
    }
}
