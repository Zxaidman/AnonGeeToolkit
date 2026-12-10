using System.Windows;
using AnonGee.Features.Structural.Resources;

namespace AnonGee.Features.Structural.RoundElementDist;

/// <summary>Round Element Distance window. All behaviour is in <see cref="RoundElementDistViewModel"/>.</summary>
public partial class RoundElementDistWindow
{
    /// <summary>Creates the window.</summary>
    public RoundElementDistWindow(RoundElementDistViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
        Icon = ToolIcons.Load(RoundElementDistCommand.ToolKey, 32);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
