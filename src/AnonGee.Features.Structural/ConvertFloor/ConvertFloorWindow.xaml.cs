using System.Windows;
using AnonGee.Features.Structural.Resources;

namespace AnonGee.Features.Structural.ConvertFloor;

/// <summary>Convert Floor window. All behaviour is in <see cref="ConvertFloorViewModel"/>.</summary>
public partial class ConvertFloorWindow
{
    /// <summary>Creates the window and reads the current selection, if any.</summary>
    public ConvertFloorWindow(ConvertFloorViewModel viewModel, bool selectOnOpen)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
        Icon = ToolIcons.Load(ConvertFloorCommand.ToolKey, 32);
        if (selectOnOpen)
        {
            Loaded += async (_, _) => await viewModel.SelectCommand.ExecuteAsync(null).ConfigureAwait(true);
        }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
