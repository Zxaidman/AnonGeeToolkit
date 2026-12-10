using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AnonGee.Features.ModelHealth.Resources;

namespace AnonGee.Features.ModelHealth.Health;

/// <summary>Model Health window. Behaviour is in <see cref="ModelHealthViewModel"/>; this file only routes row picks to it.</summary>
public partial class ModelHealthWindow
{
    private readonly ModelHealthViewModel _viewModel;
    private DataGrid? _lastGrid;

    /// <summary>Creates the window and starts the first scan.</summary>
    public ModelHealthWindow(ModelHealthViewModel viewModel, string iconKey)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        DataContext = viewModel;
        Icon = ToolIcons.Load(iconKey, 32);
        Loaded += async (_, _) => await viewModel.ScanCommand.ExecuteAsync(null).ConfigureAwait(true);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    /// <summary>Remembers which table the user worked in last, so Select acts on its rows.</summary>
    private void OnGridFocused(object sender, RoutedEventArgs e) => _lastGrid = sender as DataGrid;

    private void OnSelectClick(object sender, RoutedEventArgs e)
    {
        var rows = (_lastGrid ?? ChecksGrid).SelectedItems.Cast<object>().ToList();
        if (_viewModel.SelectCommand.CanExecute(rows))
        {
            _viewModel.SelectCommand.Execute(rows);
        }
    }

    /// <summary>Double-click on a row (not the header or scroll bar) selects that row's elements.</summary>
    private void OnRowDoubleClick(object sender, MouseButtonEventArgs e)
    {
        var row = ItemsControl.ContainerFromElement(sender as DataGrid, e.OriginalSource as DependencyObject) as DataGridRow;
        if (row is { Item: { } item } && _viewModel.SelectCommand.CanExecute(item))
        {
            _viewModel.SelectCommand.Execute(item);
            e.Handled = true;
        }
    }
}
