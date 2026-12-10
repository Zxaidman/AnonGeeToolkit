using System.Windows;
using AnonGee.Features.Views.Resources;

namespace AnonGee.Features.Views.SectionBox;

/// <summary>Section and Callout Box window. All behaviour is in <see cref="SectionBoxViewModel"/>.</summary>
public partial class SectionBoxWindow
{
    /// <summary>Creates the window and reads the selection (without starting a pick).</summary>
    public SectionBoxWindow(SectionBoxViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
        Icon = ToolIcons.Load(SectionBoxCommand.ToolKey, 32);
        Loaded += async (_, _) => await viewModel.InitialiseAsync().ConfigureAwait(true);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
