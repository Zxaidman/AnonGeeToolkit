using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;

namespace AnonGee.UI.Windows;

/// <summary>
/// Base class for every AnonGee window: loads the theme, replaces the white Windows title
/// bar with the themed one drawn by <see cref="Controls.ToolFrame"/>, and sizes the window so
/// its content fits without scrolling. Tool XAML holds only its own content.
/// </summary>
/// <remarks>
/// <para>Use as the XAML root: <c>&lt;win:ToolWindow x:Class="..." xmlns:win="clr-namespace:AnonGee.UI.Windows;assembly=AnonGee.UI"&gt;</c>.</para>
/// <para>
/// The theme is merged into the window's own resources because Revit has no WPF
/// <c>Application</c> object to hold application-wide resources.
/// </para>
/// <para>
/// Chrome: a <see cref="WindowChrome"/> removes the system title bar and border but keeps
/// resizing, Aero Snap and double-click-to-maximise. The ToolFrame header is the caption
/// (drag area) and draws minimise / maximise / close; this class handles those commands.
/// </para>
/// <para>
/// Size (standing UI rule, 2026-12-10): at its default size a window shows every button
/// and input. The XAML Width / Height are a starting point; on first load the window grows
/// to fit its content, up to 92 % of the work area, and stays centred where it opened.
/// Set <see cref="FitContentOnOpen"/> to false to keep the XAML size exactly.
/// </para>
/// </remarks>
public class ToolWindow : Window
{
    /// <summary>Largest share of the screen's work area a window grows to on its own.</summary>
    private const double MaxScreenShare = 0.92;

    /// <summary>How far past its XAML width a window may grow to fit wide content.</summary>
    private const double MaxWidthGrowth = 1.35;

    private bool _fitted;

    /// <summary>Applies the theme, chrome and defaults. Derived windows call <c>InitializeComponent</c> after this.</summary>
    public ToolWindow()
    {
        PackScheme.EnsureRegistered();
        Resources.MergedDictionaries.Add(Theme);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        MinWidth = 360;
        MinHeight = 200;

        // Themed chrome. GlassFrameThickness 0 turns off the DWM frame, so nothing white
        // is drawn around the window; the 1 DIP outline below separates it from Revit.
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 48,
            ResizeBorderThickness = new Thickness(6),
            GlassFrameThickness = new Thickness(0),
            CornerRadius = new CornerRadius(0),
            UseAeroCaptionButtons = false,
        });
        BorderThickness = new Thickness(1);
        SetResourceReference(BorderBrushProperty, "AG.Brush.Line.Strong");
        SetResourceReference(BackgroundProperty, "AG.Brush.Bg.Surface");
        SetResourceReference(ForegroundProperty, "AG.Brush.Text.Primary");

        CommandBindings.Add(new CommandBinding(SystemCommands.CloseWindowCommand, (_, _) => SystemCommands.CloseWindow(this)));
        CommandBindings.Add(new CommandBinding(SystemCommands.MinimizeWindowCommand, (_, _) => SystemCommands.MinimizeWindow(this),
            (_, e) => e.CanExecute = ResizeMode != ResizeMode.NoResize));
        CommandBindings.Add(new CommandBinding(SystemCommands.MaximizeWindowCommand, (_, _) => SystemCommands.MaximizeWindow(this),
            (_, e) => e.CanExecute = CanResize));
        CommandBindings.Add(new CommandBinding(SystemCommands.RestoreWindowCommand, (_, _) => SystemCommands.RestoreWindow(this),
            (_, e) => e.CanExecute = CanResize));

        StateChanged += (_, _) => KeepInsideScreenWhenMaximized();
        Loaded += (_, _) => FitToContentOnce();
    }

    /// <summary>
    /// The theme dictionary, parsed once and shared by every window (all windows live on
    /// Revit's single UI thread, so sharing is safe and saves re-parsing per window).
    /// Re-parsed when <see cref="Themes.AnonGeeTheme.Variant"/> changes, so windows opened
    /// after Revit switches light/dark use the new palette; open windows keep theirs.
    /// </summary>
    public static ResourceDictionary Theme => Themes.ThemePart.Load("Theme");

    /// <summary>Grow the window on first load so its content fits without scrolling. Default true.</summary>
    public bool FitContentOnOpen { get; set; } = true;

    /// <summary>True when the window can be resized, so maximise applies.</summary>
    public bool CanResize => ResizeMode is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip;

    // A maximised WindowChrome window extends past the screen by its resize frame; pad it
    // back in so the title bar and footer are not clipped.
    private void KeepInsideScreenWhenMaximized()
    {
        if (WindowState == WindowState.Maximized)
        {
            var frame = SystemParameters.WindowResizeBorderThickness;
            BorderThickness = new Thickness(frame.Left + 4, frame.Top + 4, frame.Right + 4, frame.Bottom + 4);
        }
        else
        {
            BorderThickness = new Thickness(1);
        }
    }

    private void FitToContentOnce()
    {
        if (_fitted || !FitContentOnOpen || SizeToContent != SizeToContent.Manual || Content is not UIElement content)
        {
            return;
        }

        _fitted = true;
        var work = SystemParameters.WorkArea;
        var chrome = new Size(Math.Max(0, ActualWidth - content.RenderSize.Width), Math.Max(0, ActualHeight - content.RenderSize.Height));
        var maxWidth = work.Width * MaxScreenShare;
        var maxHeight = work.Height * MaxScreenShare;
        var centre = new Point(Left + (ActualWidth / 2), Top + (ActualHeight / 2));

        // Width first: the content's natural width, within limits, so tables show their headers.
        content.Measure(new Size(double.PositiveInfinity, maxHeight - chrome.Height));
        var width = Math.Min(content.DesiredSize.Width + chrome.Width, Math.Min(maxWidth, ActualWidth * MaxWidthGrowth));
        if (width > ActualWidth + 1)
        {
            Width = width;
        }

        // Height at that width. A finite constraint keeps lists virtualised: they ask for
        // their rows up to the space offered, never every row in a long model.
        var contentWidth = Math.Max(0, Math.Max(width, ActualWidth) - chrome.Width);
        content.Measure(new Size(contentWidth, maxHeight - chrome.Height));
        var height = Math.Min(content.DesiredSize.Height + chrome.Height, maxHeight);
        if (height > ActualHeight + 1)
        {
            Height = height;
        }

        // Stay centred where WPF placed the window, and on screen.
        var newWidth = double.IsNaN(Width) ? ActualWidth : Width;
        var newHeight = double.IsNaN(Height) ? ActualHeight : Height;
        Left = Math.Max(work.Left, Math.Min(centre.X - (newWidth / 2), work.Right - newWidth));
        Top = Math.Max(work.Top, Math.Min(centre.Y - (newHeight / 2), work.Bottom - newHeight));
        content.InvalidateMeasure();
    }
}
