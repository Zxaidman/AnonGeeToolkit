using System.Windows.Media;
using AnonGee.UI.Windows;

namespace AnonGee.UI.Bulk;

/// <summary>Wires a Bulk tool's window to its view model; every Bulk window does the same.</summary>
public static class BulkToolWindows
{
    /// <summary>
    /// Sets the window's data context and icon, and loads the list when the window opens.
    /// Call after <c>InitializeComponent</c>.
    /// </summary>
    public static void Attach(ToolWindow window, BulkToolViewModel viewModel, ImageSource? icon)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(viewModel);
        window.DataContext = viewModel;
        window.Icon = icon;
        window.Loaded += async (_, _) => await viewModel.LoadCommand.ExecuteAsync(null).ConfigureAwait(true);
    }
}
