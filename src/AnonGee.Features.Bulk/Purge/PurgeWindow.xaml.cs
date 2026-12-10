using System.Windows;
using AnonGee.Features.Bulk.Resources;
using AnonGee.UI.Bulk;

namespace AnonGee.Features.Bulk.Purge;

/// <summary>Bulk Purge window. All behaviour is in <see cref="PurgeViewModel"/>.</summary>
public partial class PurgeWindow
{
    /// <summary>Creates the window; the list loads when it opens.</summary>
    public PurgeWindow(PurgeViewModel viewModel, string iconKey)
    {
        InitializeComponent();
        BulkToolWindows.Attach(this, viewModel, ToolIcons.Load(iconKey, 32));
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
