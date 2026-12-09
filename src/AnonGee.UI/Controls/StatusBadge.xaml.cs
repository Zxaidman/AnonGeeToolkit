using System.Windows;
using AnonGee.UI.Status;

namespace AnonGee.UI.Controls;

/// <summary>Footer badge showing a <see cref="StatusMessage"/>.</summary>
public partial class StatusBadge
{
    /// <summary>Identifies the <see cref="Message"/> dependency property.</summary>
    public static readonly DependencyProperty MessageProperty = DependencyProperty.Register(
        nameof(Message), typeof(StatusMessage), typeof(StatusBadge),
        new PropertyMetadata(StatusMessage.Info(string.Empty)));

    /// <summary>Creates the control.</summary>
    public StatusBadge() => InitializeComponent();

    /// <summary>The message to show.</summary>
    public StatusMessage Message
    {
        get => (StatusMessage)GetValue(MessageProperty);
        set => SetValue(MessageProperty, value);
    }
}
