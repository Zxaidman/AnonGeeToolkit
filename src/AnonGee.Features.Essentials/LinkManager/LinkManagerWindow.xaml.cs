using System.Windows;
using AnonGee.Features.Essentials.Resources;

namespace AnonGee.Features.Essentials.LinkManager;

/// <summary>Link Manager window. All behaviour is in <see cref="LinkManagerViewModel"/>.</summary>
public partial class LinkManagerWindow
{
    /// <summary>Creates the window and starts loading the links.</summary>
    public LinkManagerWindow(LinkManagerViewModel viewModel, string iconKey)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
        Icon = ToolIcons.Load(iconKey, 32);
        Loaded += async (_, _) => await viewModel.LoadCommand.ExecuteAsync(null).ConfigureAwait(true);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
