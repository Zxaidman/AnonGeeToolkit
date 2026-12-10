using System.Windows;
using AnonGee.Features.Bulk.Resources;
using AnonGee.UI.Bulk;

namespace AnonGee.Features.Bulk.WorksetAssign;

/// <summary>Bulk Workset Assign window. All behaviour is in <see cref="WorksetAssignViewModel"/>.</summary>
public partial class WorksetAssignWindow
{
    /// <summary>Creates the window; the list loads when it opens.</summary>
    public WorksetAssignWindow(WorksetAssignViewModel viewModel, string iconKey)
    {
        InitializeComponent();
        BulkToolWindows.Attach(this, viewModel, ToolIcons.Load(iconKey, 32));
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
