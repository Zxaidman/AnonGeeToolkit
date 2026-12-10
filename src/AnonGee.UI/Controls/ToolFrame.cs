using System.Windows;
using System.Windows.Controls;
using AnonGee.UI.Status;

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
/// the status badge and the window's action buttons.
/// </summary>
/// <remarks>
/// The frame has no look of its own. Its template is the implicit <c>ToolFrame</c> style in
/// <c>Themes/Frame.xaml</c>, so a new design system restyles every tool window by replacing
/// that one dictionary. Tool XAML sets only content: never colours or the header layout.
/// </remarks>
public class ToolFrame : ContentControl
{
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
}
