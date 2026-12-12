using System.Windows;
using System.Windows.Controls;

namespace AnonGee.UI.Controls;

/// <summary>
/// One numbered step of a tool: a round number, a short header ("Pick columns") and the
/// step's controls. Steps read left to right, top to bottom, so a first-time user sees where
/// to start without any help text. A step that can't be used yet is greyed
/// (<c>IsEnabled="False"</c>); a finished one shows its number in green (<see cref="IsDone"/>).
/// </summary>
/// <remarks>
/// Look: the implicit <c>ToolStep</c> style in <c>Themes/Frame.xaml</c>. Usage:
/// <c>&lt;ctl:ToolStep Number="2" Header="Set numbers" IsEnabled="{Binding HasTicked}"&gt;...&lt;/ctl:ToolStep&gt;</c>.
/// </remarks>
public class ToolStep : HeaderedContentControl
{
    /// <summary>The step's number, from 1.</summary>
    public static readonly DependencyProperty NumberProperty =
        DependencyProperty.Register(nameof(Number), typeof(int), typeof(ToolStep), new PropertyMetadata(1));

    /// <summary>True once the step is done: its number turns green.</summary>
    public static readonly DependencyProperty IsDoneProperty =
        DependencyProperty.Register(nameof(IsDone), typeof(bool), typeof(ToolStep), new PropertyMetadata(false));

    static ToolStep() => FocusableProperty.OverrideMetadata(typeof(ToolStep), new FrameworkPropertyMetadata(false));

    /// <inheritdoc cref="NumberProperty"/>
    public int Number
    {
        get => (int)GetValue(NumberProperty);
        set => SetValue(NumberProperty, value);
    }

    /// <inheritdoc cref="IsDoneProperty"/>
    public bool IsDone
    {
        get => (bool)GetValue(IsDoneProperty);
        set => SetValue(IsDoneProperty, value);
    }
}
