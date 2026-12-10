using System.Windows;
using System.Windows.Controls;
using AnonGee.UI.Controls;

namespace AnonGee.UI.Dialogs;

/// <summary>Themed replacement for <c>MessageBox</c>: one message and one to four buttons.</summary>
/// <remarks>The message is a read-only text box so the user can select and copy it.</remarks>
public partial class MessageWindow
{
    /// <summary>Creates the dialog.</summary>
    /// <param name="title">Header text.</param>
    /// <param name="message">Body text.</param>
    /// <param name="kind">Accent colour.</param>
    /// <param name="buttons">Button captions, left to right. The last one is the default.</param>
    /// <param name="cancelIndex">Which button Esc presses, or -1 for none.</param>
    public MessageWindow(string title, string message, MessageKind kind, IReadOnlyList<string> buttons, int cancelIndex)
    {
        ArgumentNullException.ThrowIfNull(buttons);
        InitializeComponent();
        Title = title;
        Frame.Header = title;
        Frame.Accent = kind switch
        {
            MessageKind.Error => ToolAccent.Danger,
            MessageKind.Warning => ToolAccent.Danger,
            _ => ToolAccent.Primary,
        };
        MessageText.Text = message;

        for (var i = 0; i < buttons.Count; i++)
        {
            var index = i;
            var isLast = i == buttons.Count - 1;
            var button = new Button
            {
                Content = buttons[i],
                MinWidth = 84,
                Margin = new Thickness(i == 0 ? 0 : 8, 0, 0, 0),
                IsDefault = isLast && cancelIndex != i,
                IsCancel = i == cancelIndex,
                Style = (Style)FindResource(isLast ? (kind == MessageKind.Warning && buttons.Count > 1 ? "ButtonDanger" : "ButtonPrimary") : "ButtonGhost"),
            };
            button.Click += (_, _) =>
            {
                ChosenIndex = index;
                DialogResult = true;
            };
            Buttons.Children.Add(button);
        }
    }

    /// <summary>The button the user pressed, or -1 when the window was closed.</summary>
    public int ChosenIndex { get; private set; } = -1;
}
