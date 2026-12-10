using System.Windows;
using System.Windows.Input;
using AnonGee.Features.Filters.Resources;

namespace AnonGee.Features.Filters.FilterParameter;

/// <summary>One / Multi Filter Parameter window. Behaviour is in <see cref="FilterParameterViewModel"/>.</summary>
public partial class FilterParameterWindow
{
    /// <summary>Creates the window and reads the scope's categories.</summary>
    public FilterParameterWindow(FilterParameterViewModel viewModel, string iconKey)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
        Icon = ToolIcons.Load(iconKey, 32);

        // Multi lists several conditions and edits, so one value column could not say which.
        if (viewModel.IsMulti)
        {
            FilterValueColumn.Visibility = Visibility.Collapsed;
            EditPreviewColumn.Visibility = Visibility.Collapsed;
        }

        viewModel.CloseRequested += (_, _) => Close();
        Loaded += async (_, _) => await viewModel.LoadCategoriesCommand.ExecuteAsync(null).ConfigureAwait(true);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    // Space flips the tick of every highlighted row at once, following the first one.
    private void OnGridKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Space || Grid.SelectedItems.Count == 0 || Grid.SelectedItems[0] is not PreviewRow first)
        {
            return;
        }

        var value = !first.IsChecked;
        foreach (var row in Grid.SelectedItems.OfType<PreviewRow>())
        {
            row.IsChecked = value;
        }

        e.Handled = true;
    }
}
