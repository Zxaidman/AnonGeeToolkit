using System.Windows;
using AnonGee.Features.Essentials.Resources;
using AnonGee.UI.Bulk;

namespace AnonGee.Features.Essentials.RotateColumn;

/// <summary>Rotate Column window. All behaviour is in <see cref="RotateColumnViewModel"/>.</summary>
public partial class RotateColumnWindow
{
    /// <summary>Creates the window; the columns load when it opens.</summary>
    public RotateColumnWindow(RotateColumnViewModel viewModel, string iconKey)
    {
        InitializeComponent();
        BulkToolWindows.Attach(this, viewModel, ToolIcons.Load(iconKey, 32));
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
