using System.Windows;
using AnonGee.Features.Essentials.Resources;

namespace AnonGee.Features.Essentials.BulkTools;

/// <summary>Bulk Delete window. All behaviour is in <see cref="BulkDeleteViewModel"/>.</summary>
public partial class BulkDeleteWindow
{
    /// <summary>Creates the window and starts loading the list.</summary>
    public BulkDeleteWindow(BulkDeleteViewModel viewModel, string iconKey)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
        Icon = ToolIcons.Load(iconKey, 32);
        Loaded += async (_, _) => await viewModel.LoadCommand.ExecuteAsync(null).ConfigureAwait(true);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
