using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AnonGee.Core.Product;
using AnonGee.Core.Settings;
using AnonGee.UI.About;
using AnonGee.UI.Appearance;
using AnonGee.UI.Themes;
using AnonGee.UI.Windows;

namespace AnonGee.UI.Tests;

/// <summary>The one light / dark setting reaches every window, including open ones.</summary>
public class AppearanceTests
{
    private sealed class MemoryStore : ISettingsStore
    {
        private readonly Dictionary<string, object> _saved = new(StringComparer.Ordinal);

        public T Load<T>(string key)
            where T : class, new() => _saved.TryGetValue(key, out var value) ? (T)value : new T();

        public void Save<T>(string key, T settings)
            where T : class => _saved[key] = settings;
    }

    [Theory]
    [InlineData(AppearanceMode.FollowRevit, false, ThemeVariant.Light)]
    [InlineData(AppearanceMode.FollowRevit, true, ThemeVariant.Dark)]
    [InlineData(AppearanceMode.Light, true, ThemeVariant.Light)]
    [InlineData(AppearanceMode.Dark, false, ThemeVariant.Dark)]
    public void The_setting_and_revit_decide_the_palette(AppearanceMode mode, bool revitIsDark, ThemeVariant expected) => Sta.Run(() =>
    {
        _ = new AppearanceService(new MemoryStore()) { HostIsDark = revitIsDark, Theme = mode };
        Assert.Equal(expected, AnonGeeTheme.Variant);
    });

    [Fact]
    public void The_choice_is_remembered() => Sta.Run(() =>
    {
        var store = new MemoryStore();
        _ = new AppearanceService(store) { Theme = AppearanceMode.Dark };
        Assert.Equal(AppearanceMode.Dark, new AppearanceService(store).Theme);
    });

    [Fact]
    public void An_open_window_changes_at_once() => Sta.Run(() =>
    {
        AnonGeeTheme.Variant = ThemeVariant.Light;
        var button = new Button { Content = "Close" };
        var panel = new StackPanel { Children = { button, new DataGrid(), new TextBox() } };
        Offscreen.Show(new ToolWindow { Content = panel }, inspect: window =>
        {
            button.Style = (Style)button.FindResource("ButtonSecondary");
            foreach (var variant in new[] { ThemeVariant.Dark, ThemeVariant.Light })
            {
                AnonGeeTheme.Variant = variant;
                window.UpdateLayout();
                Assert.Equal(Token("AG.Color.Bg.Canvas"), ((SolidColorBrush)window.Background).Color);
                Assert.Equal(Token("AG.Color.Control.Bg"), ((SolidColorBrush)button.Background).Color);
                foreach (var control in panel.Children.OfType<Control>().Skip(1))
                {
                    Assert.Equal(Token("AG.Color.Text.Primary"), ((SolidColorBrush)control.Foreground).Color);
                }
            }

            Color Token(string key) => (Color)window.FindResource(key);
        });
    });

    /// <summary>The focus ring is drawn outside the control's own tree; its colour must still resolve.</summary>
    [Fact]
    public void Every_control_can_draw_its_focus_ring() => Sta.Run(() =>
    {
        var layer = new AdornerHost();
        Offscreen.Show(new ToolWindow { Content = layer.Target }, inspect: _ => Assert.True(layer.RingBrushResolves()));
    });

    private sealed class AdornerHost
    {
        public Button Target { get; } = new() { Content = "Focus" };

        public bool RingBrushResolves()
        {
            var layer = System.Windows.Documents.AdornerLayer.GetAdornerLayer(Target);
            return layer is not null && layer.TryFindResource("AG.Brush.Focus.Ring") is SolidColorBrush;
        }
    }

    public static TheoryData<ThemeVariant, double> Sheets() => new()
    {
        { ThemeVariant.Light, 1.0 }, { ThemeVariant.Light, 2.0 }, { ThemeVariant.Dark, 1.0 }, { ThemeVariant.Dark, 2.0 },
    };

    /// <summary>The Settings window with a choice made, as the user sees it.</summary>
    [Fact]
    public void Settings_window_shows_the_choice() => Sta.Run(() =>
    {
        var viewModel = new SettingsViewModel(new AppearanceService(new MemoryStore()));
        Offscreen.Show(new SettingsWindow(viewModel), inspect: window =>
        {
            Snapshots.Save((FrameworkElement)window.Content, "_Settings.Light", 2);
            viewModel.Theme = AppearanceMode.Dark;
            window.UpdateLayout();
            Snapshots.Save((FrameworkElement)window.Content, "_Settings.Dark", 2);
        });
        Assert.Equal(ThemeVariant.Dark, AnonGeeTheme.Variant);
    });

    /// <summary>The About window as the user sees it, light and dark.</summary>
    [Fact]
    public void About_window_shows_the_version() => Sta.Run(() =>
    {
        const string build = "3.3.0-alpha.2+ff946f4c90dcd949658bd3bfb071b3ece44cd580";
        var viewModel = new AboutViewModel(ProductVersion.Parse(build), "Autodesk Revit 2025.4 (25.4.0.32)");
        Assert.Contains(build, viewModel.Details, StringComparison.Ordinal); // Copy gives the full string.
        AnonGeeTheme.Variant = ThemeVariant.Light;
        Offscreen.Show(new AboutWindow(viewModel), inspect: window =>
        {
            Snapshots.Save((FrameworkElement)window.Content, "_About.Light", 2);
            AnonGeeTheme.Variant = ThemeVariant.Dark;
            window.UpdateLayout();
            Snapshots.Save((FrameworkElement)window.Content, "_About.Dark", 2);
        });
    });

    /// <summary>Draws every shared control in every state; the pictures are for people to check.</summary>
    [Theory]
    [MemberData(nameof(Sheets))]
    public void Control_gallery_renders(ThemeVariant variant, double scale) => Sta.Run(() =>
    {
        AnonGeeTheme.Variant = variant;
        var gallery = ControlGallery.Build(ToolWindow.Theme);
        var host = new Window { Content = new ScrollViewer { Content = gallery, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto } };
        Offscreen.Show(host, inspect: _ =>
        {
            Assert.True(gallery.ActualHeight > 400);
            Snapshots.Save(gallery, FormattableString.Invariant($"_Controls.{variant}.{scale * 100}pct"), scale);
        });
    });
}
