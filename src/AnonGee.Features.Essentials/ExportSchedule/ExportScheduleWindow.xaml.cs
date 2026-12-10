using System.Windows;
using AnonGee.Features.Essentials.Resources;

namespace AnonGee.Features.Essentials.ExportSchedule;

/// <summary>Export Schedule window. All behaviour is in <see cref="ExportScheduleViewModel"/>.</summary>
public partial class ExportScheduleWindow
{
    /// <summary>Creates the window and starts loading the list.</summary>
    public ExportScheduleWindow(ExportScheduleViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
        Icon = ToolIcons.Load(ExportScheduleCommand.ToolKey, 32);
        viewModel.CloseRequested += (_, _) => Close();
        Loaded += async (_, _) => await viewModel.LoadCommand.ExecuteAsync(null).ConfigureAwait(true);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
