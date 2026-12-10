using System.Windows;
using AnonGee.Features.Bulk.Resources;
using AnonGee.UI.Bulk;

namespace AnonGee.Features.Bulk.Duplicate;

/// <summary>Bulk Duplicate window. All behaviour is in <see cref="DuplicateViewModel"/>.</summary>
public partial class DuplicateWindow
{
    /// <summary>Creates the window; the list loads when it opens.</summary>
    public DuplicateWindow(DuplicateViewModel viewModel, string iconKey)
    {
        InitializeComponent();
        BulkToolWindows.Attach(this, viewModel, ToolIcons.Load(iconKey, 32));
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
