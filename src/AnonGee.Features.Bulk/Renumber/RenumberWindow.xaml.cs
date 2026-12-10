using System.Windows;
using AnonGee.Features.Bulk.Resources;
using AnonGee.UI.Bulk;

namespace AnonGee.Features.Bulk.Renumber;

/// <summary>Bulk Renumber window. All behaviour is in <see cref="RenumberViewModel"/>.</summary>
public partial class RenumberWindow
{
    /// <summary>Creates the window; the list loads when it opens.</summary>
    public RenumberWindow(RenumberViewModel viewModel, string iconKey)
    {
        InitializeComponent();
        BulkToolWindows.Attach(this, viewModel, ToolIcons.Load(iconKey, 32));
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
