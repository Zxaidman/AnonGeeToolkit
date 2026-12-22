using System.Windows;
using AnonGee.Features.Structural.Resources;

namespace AnonGee.Features.Structural.ConvertColumn;

/// <summary>Convert Column window. All behaviour is in <see cref="ConvertColumnViewModel"/>.</summary>
public partial class ConvertColumnWindow
{
    /// <summary>Creates the window and reads the current selection, if any.</summary>
    public ConvertColumnWindow(ConvertColumnViewModel viewModel, bool selectOnOpen)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
        Icon = ToolIcons.Load(ConvertColumnCommand.ToolKey, 32);
        if (selectOnOpen)
        {
            Loaded += async (_, _) => await viewModel.SelectCommand.ExecuteAsync(null).ConfigureAwait(true);
        }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
