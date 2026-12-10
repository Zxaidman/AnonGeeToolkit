using System.Windows;
using AnonGee.UI.Status;

namespace AnonGee.UI.Dialogs;

/// <summary>
/// The generic pick list. Single-pick mode is a check list that keeps at most one row ticked,
/// so both modes share one look and one search behaviour.
/// </summary>
public partial class PickListWindow
{
    private readonly Func<bool> _hasSelection;

    /// <summary>Creates the dialog over <paramref name="list"/> (a <c>CheckList&lt;T&gt;</c>).</summary>
    internal PickListWindow(string title, string prompt, string confirmText, object list, Func<bool> hasSelection)
    {
        _hasSelection = hasSelection;
        InitializeComponent();
        Title = title;
        Frame.Header = title;
        PromptText.Text = prompt;
        PromptText.Visibility = string.IsNullOrEmpty(prompt) ? Visibility.Collapsed : Visibility.Visible;
        ConfirmButton.Content = confirmText;
        List.DataContext = list;
    }

    private void OnConfirmClick(object sender, RoutedEventArgs e)
    {
        if (!_hasSelection())
        {
            Frame.Status = StatusMessage.Error("Pick at least one item.");
            return;
        }

        DialogResult = true;
    }
}
