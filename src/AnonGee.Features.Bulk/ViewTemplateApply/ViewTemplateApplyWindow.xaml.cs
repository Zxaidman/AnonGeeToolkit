using System.Windows;
using AnonGee.Features.Bulk.Resources;
using AnonGee.UI.Bulk;

namespace AnonGee.Features.Bulk.ViewTemplateApply;

/// <summary>Bulk View Template Apply window. All behaviour is in <see cref="ViewTemplateApplyViewModel"/>.</summary>
public partial class ViewTemplateApplyWindow
{
    /// <summary>Creates the window; the list loads when it opens.</summary>
    public ViewTemplateApplyWindow(ViewTemplateApplyViewModel viewModel, string iconKey)
    {
        InitializeComponent();
        BulkToolWindows.Attach(this, viewModel, ToolIcons.Load(iconKey, 32));
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
