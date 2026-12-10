using System.Windows;
using AnonGee.Features.Essentials.Resources;

namespace AnonGee.Features.Essentials.JoinPriority;

/// <summary>Join Priority window. All behaviour is in <see cref="JoinPriorityViewModel"/>.</summary>
public partial class JoinPriorityWindow
{
    /// <summary>Creates the window and reads the selection.</summary>
    public JoinPriorityWindow(JoinPriorityViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
        Icon = ToolIcons.Load(JoinPriorityCommand.ToolKey, 32);
        Loaded += async (_, _) => await viewModel.LoadCommand.ExecuteAsync(null).ConfigureAwait(true);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
