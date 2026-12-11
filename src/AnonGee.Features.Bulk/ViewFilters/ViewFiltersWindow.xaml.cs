using System.Windows;
using AnonGee.Features.Bulk.Resources;
using AnonGee.UI.Bulk;

namespace AnonGee.Features.Bulk.ViewFilters;

/// <summary>Bulk View Filters window. All behaviour is in <see cref="ViewFiltersViewModel"/>.</summary>
public partial class ViewFiltersWindow
{
    /// <summary>Creates the window; the list loads when it opens.</summary>
    public ViewFiltersWindow(ViewFiltersViewModel viewModel, string iconKey)
    {
        InitializeComponent();
        BulkToolWindows.Attach(this, viewModel, ToolIcons.Load(iconKey, 32));
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
