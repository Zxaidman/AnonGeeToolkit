using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;

namespace AnonGee.UI.Windows;

/// <summary>
/// Base class for every AnonGee window: loads the theme, replaces the white Windows title
/// bar with the themed one drawn by <see cref="Controls.ToolFrame"/>, and sizes the window
/// from its <see cref="Kind"/>. Tool XAML holds only its own content.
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
/// Size (standing UI rule, 2026-12-10): every window sets <see cref="Kind"/> and nothing
/// else about its size. The kind fixes the aspect ratio and sizes the window as a share of
/// the screen's work area (<see cref="WindowKinds"/>); Width, Height, SizeToContent and
/// ResizeMode in tool XAML are not allowed, and the UI tests enforce it.
/// </para>
/// </remarks>
public class ToolWindow : Window
{
    /// <summary>Applies the theme, chrome and defaults. Derived windows call <c>InitializeComponent</c> after this.</summary>
    public ToolWindow()
    {
        PackScheme.EnsureRegistered();
        Resources.MergedDictionaries.Add(Theme);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);

        // Themed chrome. GlassFrameThickness 0 turns off the DWM frame, so nothing white
        // is drawn around the window; the 1 DIP outline below separates it from Revit.
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            // The 36 DIP title bar and no more: the resize border's 6 DIP is added to this, and
            // a taller caption swallows clicks on the controls just below it.
            CaptionHeight = 30,
            ResizeBorderThickness = new Thickness(6),
            GlassFrameThickness = new Thickness(0),
            CornerRadius = new CornerRadius(0),
            UseAeroCaptionButtons = false,
        });
        BorderThickness = new Thickness(1);
        SetResourceReference(BorderBrushProperty, "AG.Brush.Line.Strong");
        SetResourceReference(BackgroundProperty, "AG.Brush.Bg.Canvas");
        SetResourceReference(ForegroundProperty, "AG.Brush.Text.Primary");

        CommandBindings.Add(new CommandBinding(SystemCommands.CloseWindowCommand, (_, _) => SystemCommands.CloseWindow(this)));
        CommandBindings.Add(new CommandBinding(SystemCommands.MinimizeWindowCommand, (_, _) => SystemCommands.MinimizeWindow(this),
            (_, e) => e.CanExecute = ResizeMode != ResizeMode.NoResize));
        CommandBindings.Add(new CommandBinding(SystemCommands.MaximizeWindowCommand, (_, _) => SystemCommands.MaximizeWindow(this),
            (_, e) => e.CanExecute = CanResize));
        CommandBindings.Add(new CommandBinding(SystemCommands.RestoreWindowCommand, (_, _) => SystemCommands.RestoreWindow(this),
            (_, e) => e.CanExecute = CanResize));

        StateChanged += (_, _) => KeepInsideScreenWhenMaximized();
        Closing += (_, _) =>
        {
            SavePlacement();
            (DataContext as IRemembersChoices)?.SaveChoices();
        };
    }

    /// <summary>
    /// The theme dictionary, parsed once and shared by every window (all windows live on
    /// Revit's single UI thread, so sharing is safe and saves re-parsing per window).
    /// Its brushes change in place when <see cref="Themes.AnonGeeTheme.Variant"/> changes.
    /// </summary>
    public static ResourceDictionary Theme => Themes.ThemePart.Load("Theme");

    /// <summary>
    /// The window type, which sets the size and shape. Required: set it on the XAML root,
    /// <c>Kind="Picker"</c>. See <see cref="WindowKind"/>.
    /// </summary>
    public WindowKind Kind { get; set; }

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

    /// <inheritdoc />
    /// <remarks>Runs when the XAML has been read (Kind is set) and before the window is placed.</remarks>
    protected override void OnInitialized(EventArgs e)
    {
        base.OnInitialized(e);
        ApplyKind();
    }

    /// <summary>
    /// Sizes the window for <see cref="Kind"/> on the primary screen's work area, then moves it
    /// to where the user last left this tool, if that place is still on screen.
    /// </summary>
    public void ApplyKind()
    {
        ApplyKind(new Size(SystemParameters.WorkArea.Width, SystemParameters.WorkArea.Height));
        RestorePlacement();
    }

    /// <summary>The key this window's size and position are remembered under: its class.</summary>
    protected virtual string PlacementKey => GetType().FullName ?? GetType().Name;

    // Fixed-size windows (Confirm) always open centred; the rest reopen where they were closed.
    private bool RemembersPlacement => Kind != WindowKind.Unset && WindowKinds.Spec(Kind).Resizable;

    private void RestorePlacement()
    {
        if (!RemembersPlacement)
        {
            return;
        }

        var screen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        if (WindowPlacement.Restore(PlacementKey, screen, new Size(MinWidth, MinHeight)) is { } saved)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = saved.X;
            Top = saved.Y;
            Width = saved.Width;
            Height = saved.Height;
        }
    }

    private void SavePlacement()
    {
        if (RemembersPlacement)
        {
            WindowPlacement.Save(PlacementKey, WindowState == WindowState.Normal ? new Rect(Left, Top, ActualWidth, ActualHeight) : RestoreBounds);
        }
    }

    /// <summary>Sizes the window for <see cref="Kind"/> on a work area of <paramref name="workArea"/> (tests pass a fixed screen).</summary>
    public void ApplyKind(Size workArea)
    {
        if (Kind == WindowKind.Unset)
        {
            return; // the UI tests fail such a window; at run time keep WPF's default size
        }

        var size = WindowKinds.SizeFor(Kind, workArea);
        var spec = WindowKinds.Spec(Kind);
        SizeToContent = SizeToContent.Manual;
        Width = size.Width;
        Height = size.Height;
        ResizeMode = spec.Resizable ? ResizeMode.CanResize : ResizeMode.NoResize;
        MinWidth = Math.Min(size.Width, spec.MinWidth * 0.8);
        MinHeight = Math.Min(size.Height, spec.MinWidth * 0.8 / spec.Ratio);
    }
}
