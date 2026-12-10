using System.Windows;
using AnonGee.Features.Bulk.Resources;
using AnonGee.UI.Bulk;

namespace AnonGee.Features.Bulk.ParameterEdit;

/// <summary>Bulk Parameter Edit window. All behaviour is in <see cref="ParameterEditViewModel"/>.</summary>
public partial class ParameterEditWindow
{
    /// <summary>Creates the window; the list loads when it opens.</summary>
    public ParameterEditWindow(ParameterEditViewModel viewModel, string iconKey)
    {
        InitializeComponent();
        BulkToolWindows.Attach(this, viewModel, ToolIcons.Load(iconKey, 32));
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
