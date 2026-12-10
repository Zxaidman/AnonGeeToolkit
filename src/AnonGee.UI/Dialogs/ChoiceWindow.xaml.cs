using System.Windows;

namespace AnonGee.UI.Dialogs;

/// <summary>A few large option buttons; the C# counterpart of pyRevit's <c>CommandSwitchWindow</c>.</summary>
public partial class ChoiceWindow
{
    /// <summary>Creates the dialog.</summary>
    public ChoiceWindow(string title, string message, IReadOnlyList<string> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        InitializeComponent();
        Title = title;
        Frame.Header = title;
        MessageText.Text = message;
        MessageText.Visibility = string.IsNullOrEmpty(message) ? Visibility.Collapsed : Visibility.Visible;
        Options.ItemsSource = options.Select((text, index) => new { Text = text, Index = index }).ToList();
    }

    /// <summary>The chosen option, or -1.</summary>
    public int ChosenIndex { get; private set; } = -1;

    private void OnOptionClick(object sender, RoutedEventArgs e)
    {
        ChosenIndex = (int)((FrameworkElement)sender).Tag;
        DialogResult = true;
    }
}
