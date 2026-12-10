using System.Windows;
using AnonGee.Features.Modeling.Resources;

namespace AnonGee.Features.Modeling.RcAutomation;

/// <summary>RC Automation window. All behaviour is in <see cref="RcAutomationViewModel"/>.</summary>
public partial class RcAutomationWindow
{
    /// <summary>The window's tool key (icon and single-instance key).</summary>
    public const string ToolKey = "RcAutomation";

    /// <summary>Creates the window.</summary>
    public RcAutomationWindow(RcAutomationViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
        Icon = ToolIcons.Load(ToolKey, 32);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
