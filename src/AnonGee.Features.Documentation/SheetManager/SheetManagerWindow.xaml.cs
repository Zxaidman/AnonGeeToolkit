using System.Windows;
using AnonGee.Features.Documentation.Resources;

namespace AnonGee.Features.Documentation.SheetManager;

/// <summary>Sheet Manager window. All behaviour is in <see cref="SheetManagerViewModel"/>.</summary>
public partial class SheetManagerWindow
{
    /// <summary>Creates the window and starts reading the model.</summary>
    public SheetManagerWindow(SheetManagerViewModel viewModel, string iconKey)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
        Icon = ToolIcons.Load(iconKey, 32);
        Loaded += async (_, _) => await viewModel.LoadCommand.ExecuteAsync(null).ConfigureAwait(true);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
