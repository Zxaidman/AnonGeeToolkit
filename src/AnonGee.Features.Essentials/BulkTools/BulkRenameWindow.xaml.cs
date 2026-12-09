using System.Windows;
using AnonGee.Features.Essentials.Resources;

namespace AnonGee.Features.Essentials.BulkTools;

/// <summary>Bulk Rename window. All behaviour is in <see cref="BulkRenameViewModel"/>.</summary>
public partial class BulkRenameWindow
{
    /// <summary>Creates the window and starts loading the names.</summary>
    public BulkRenameWindow(BulkRenameViewModel viewModel, string iconKey)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
        Icon = ToolIcons.Load(iconKey, 32);
        Loaded += async (_, _) => await viewModel.LoadCommand.ExecuteAsync(null).ConfigureAwait(true);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
