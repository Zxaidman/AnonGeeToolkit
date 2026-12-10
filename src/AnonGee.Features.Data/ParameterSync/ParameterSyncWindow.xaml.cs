using System.Windows;
using AnonGee.Features.Data.Resources;

namespace AnonGee.Features.Data.ParameterSync;

/// <summary>Parameter Sync window. All behaviour is in <see cref="ParameterSyncViewModel"/>.</summary>
public partial class ParameterSyncWindow
{
    /// <summary>Creates the window and starts loading the lists.</summary>
    public ParameterSyncWindow(ParameterSyncViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
        Icon = ToolIcons.Load(ParameterSyncCommand.ToolKey, 32);
        Loaded += async (_, _) => await viewModel.LoadCommand.ExecuteAsync(null).ConfigureAwait(true);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
