using System.Windows;
using System.Windows.Controls;
using System.Windows.Shell;
using AnonGee.UI.Status;
using AnonGee.UI.Windows;

namespace AnonGee.UI.Controls;

/// <summary>Which accent colour a tool window's header rule uses.</summary>
public enum ToolAccent
{
    /// <summary>Brand accent: tools that create or change.</summary>
    Primary,

    /// <summary>Danger accent: tools that delete.</summary>
    Danger,

    /// <summary>Neutral accent: read-only tools (reports, checks).</summary>
    Neutral,
}

/// <summary>
/// The frame every AnonGee window shares: header, accent rule, content, and a footer with
/// the status badge and the window's action buttons. Inside a <see cref="ToolWindow"/> the
/// header is also the window's title bar: it is the drag area and carries the minimise,
/// maximise and close buttons, in place of the white Windows title bar.
/// </summary>
/// <remarks>
/// The frame has no look of its own. Its template is the implicit <c>ToolFrame</c> style in
/// <c>Themes/Frame.xaml</c>, so a new design system restyles every tool window by replacing
/// that one dictionary. Tool XAML sets only content: never colours or the header layout.
/// </remarks>
[TemplatePart(Name = TitleBarPart, Type = typeof(FrameworkElement))]
public class ToolFrame : ContentControl
{
    /// <summary>Template part: the header, used as the window caption.</summary>
    public const string TitleBarPart = "PART_TitleBar";

    private static readonly DependencyPropertyKey ShowCaptionButtonsKey =
        DependencyProperty.RegisterReadOnly(nameof(ShowCaptionButtons), typeof(bool), typeof(ToolFrame), new PropertyMetadata(false));

    private static readonly DependencyPropertyKey CanMinimizeKey =
        DependencyProperty.RegisterReadOnly(nameof(CanMinimize), typeof(bool), typeof(ToolFrame), new PropertyMetadata(false));

    private static readonly DependencyPropertyKey CanMaximizeKey =
        DependencyProperty.RegisterReadOnly(nameof(CanMaximize), typeof(bool), typeof(ToolFrame), new PropertyMetadata(false));

    private static readonly DependencyPropertyKey IsWindowMaximizedKey =
        DependencyProperty.RegisterReadOnly(nameof(IsWindowMaximized), typeof(bool), typeof(ToolFrame), new PropertyMetadata(false));

    /// <summary>True inside a <see cref="ToolWindow"/>: the header draws the window buttons.</summary>
    public static readonly DependencyProperty ShowCaptionButtonsProperty = ShowCaptionButtonsKey.DependencyProperty;

    /// <summary>True when the window can be minimised.</summary>
    public static readonly DependencyProperty CanMinimizeProperty = CanMinimizeKey.DependencyProperty;

    /// <summary>True when the window can be maximised.</summary>
    public static readonly DependencyProperty CanMaximizeProperty = CanMaximizeKey.DependencyProperty;

    /// <summary>True while the window is maximised (the button shows Restore).</summary>
    public static readonly DependencyProperty IsWindowMaximizedProperty = IsWindowMaximizedKey.DependencyProperty;

    private FrameworkElement? _titleBar;
    private ToolWindow? _window;

    /// <summary>Creates the frame.</summary>
    public ToolFrame()
    {
        Loaded += (_, _) => AttachToWindow();
        Unloaded += (_, _) => DetachFromWindow();
    }

    /// <inheritdoc cref="ShowCaptionButtonsProperty"/>
    public bool ShowCaptionButtons => (bool)GetValue(ShowCaptionButtonsProperty);

    /// <inheritdoc cref="CanMinimizeProperty"/>
    public bool CanMinimize => (bool)GetValue(CanMinimizeProperty);

    /// <inheritdoc cref="CanMaximizeProperty"/>
    public bool CanMaximize => (bool)GetValue(CanMaximizeProperty);

    /// <inheritdoc cref="IsWindowMaximizedProperty"/>
    public bool IsWindowMaximized => (bool)GetValue(IsWindowMaximizedProperty);

    /// <summary>Header text.</summary>
    public static readonly DependencyProperty HeaderProperty =
        DependencyProperty.Register(nameof(Header), typeof(string), typeof(ToolFrame), new PropertyMetadata(string.Empty));

    /// <summary>Optional second header line (what the tool does, or the active model).</summary>
    public static readonly DependencyProperty SubtitleProperty =
        DependencyProperty.Register(nameof(Subtitle), typeof(string), typeof(ToolFrame), new PropertyMetadata(string.Empty));

    /// <summary>Accent colour of the header rule.</summary>
    public static readonly DependencyProperty AccentProperty =
        DependencyProperty.Register(nameof(Accent), typeof(ToolAccent), typeof(ToolFrame), new PropertyMetadata(ToolAccent.Primary));

    /// <summary>Message in the footer badge; null hides it.</summary>
    public static readonly DependencyProperty StatusProperty =
        DependencyProperty.Register(nameof(Status), typeof(StatusMessage), typeof(ToolFrame), new PropertyMetadata(null));

    /// <summary>Right-hand footer content, normally the action buttons.</summary>
    public static readonly DependencyProperty FooterProperty =
        DependencyProperty.Register(nameof(Footer), typeof(object), typeof(ToolFrame), new PropertyMetadata(null));

    /// <summary>Shows the busy bar under the header while true.</summary>
    public static readonly DependencyProperty IsBusyProperty =
        DependencyProperty.Register(nameof(IsBusy), typeof(bool), typeof(ToolFrame), new PropertyMetadata(false));

    /// <inheritdoc cref="HeaderProperty"/>
    public string Header
    {
        get => (string)GetValue(HeaderProperty);
        set => SetValue(HeaderProperty, value);
    }

    /// <inheritdoc cref="SubtitleProperty"/>
    public string Subtitle
    {
        get => (string)GetValue(SubtitleProperty);
        set => SetValue(SubtitleProperty, value);
    }

    /// <inheritdoc cref="AccentProperty"/>
    public ToolAccent Accent
    {
        get => (ToolAccent)GetValue(AccentProperty);
        set => SetValue(AccentProperty, value);
    }

    /// <inheritdoc cref="StatusProperty"/>
    public StatusMessage? Status
    {
        get => (StatusMessage?)GetValue(StatusProperty);
        set => SetValue(StatusProperty, value);
    }

    /// <inheritdoc cref="FooterProperty"/>
    public object? Footer
    {
        get => GetValue(FooterProperty);
        set => SetValue(FooterProperty, value);
    }

    /// <inheritdoc cref="IsBusyProperty"/>
    public bool IsBusy
    {
        get => (bool)GetValue(IsBusyProperty);
        set => SetValue(IsBusyProperty, value);
    }

    /// <inheritdoc />
    public override void OnApplyTemplate()
    {
        if (_titleBar is not null)
        {
            _titleBar.SizeChanged -= OnTitleBarSizeChanged;
        }

        base.OnApplyTemplate();
        _titleBar = GetTemplateChild(TitleBarPart) as FrameworkElement;
        if (_titleBar is not null)
        {
            _titleBar.SizeChanged += OnTitleBarSizeChanged;
        }
    }

    private void AttachToWindow()
    {
        if (_window is not null || Window.GetWindow(this) is not ToolWindow window || !ReferenceEquals(window.Content, this))
        {
            return;
        }

        _window = window;
        SetValue(ShowCaptionButtonsKey, true);
        SetValue(CanMinimizeKey, window.ResizeMode != ResizeMode.NoResize);
        SetValue(CanMaximizeKey, window.CanResize);
        window.StateChanged += OnWindowStateChanged;
        OnWindowStateChanged(window, EventArgs.Empty);
        UpdateCaptionHeight();
    }

    private void DetachFromWindow()
    {
        if (_window is null)
        {
            return;
        }

        _window.StateChanged -= OnWindowStateChanged;
        _window = null;
    }

    private void OnWindowStateChanged(object? sender, EventArgs e) =>
        SetValue(IsWindowMaximizedKey, _window?.WindowState == WindowState.Maximized);

    private void OnTitleBarSizeChanged(object sender, SizeChangedEventArgs e) => UpdateCaptionHeight();

    // The drag area is exactly the header, whatever its height (one or two lines).
    private void UpdateCaptionHeight()
    {
        if (_window is not null && _titleBar is { ActualHeight: > 0 } && WindowChrome.GetWindowChrome(_window) is { IsFrozen: false } chrome)
        {
            chrome.CaptionHeight = _titleBar.ActualHeight;
        }
    }
}
