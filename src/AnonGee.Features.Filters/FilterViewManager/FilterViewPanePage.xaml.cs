using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AnonGee.Core.Filters;
using AnonGee.UI.Windows;

namespace AnonGee.Features.Filters.FilterViewManager;

/// <summary>The pane's content. Behaviour is in <see cref="FilterViewPaneViewModel"/>; this file only reshapes it to its dock.</summary>
public partial class FilterViewPanePage
{
    private readonly FilterViewPaneViewModel _viewModel;

    /// <summary>Creates the page.</summary>
    public FilterViewPanePage(FilterViewPaneViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);

        // Before InitializeComponent, so the theme's styles resolve as the XAML loads.
        Resources.MergedDictionaries.Add(ToolWindow.Theme);
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        SizeChanged += (_, _) => Reshape();
    }

    // Docked top or bottom the rules run across and scroll sideways; at either edge they stack
    // and scroll down. It follows the dock, so a long list is reachable either way.
    private void Reshape()
    {
        var vertical = PaneLayout.WantsVertical(ActualWidth, ActualHeight);
        if (vertical == _viewModel.IsVertical && IsLoaded)
        {
            return;
        }

        _viewModel.IsVertical = vertical;
        DockPanel.SetDock(Actions, vertical ? Dock.Top : Dock.Right);
        Actions.Margin = vertical ? new Thickness(0, 0, 0, 6) : new Thickness(6, 0, 0, 0);
        Scroll.VerticalScrollBarVisibility = vertical ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        Scroll.HorizontalScrollBarVisibility = vertical ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
    }

    // A strip scrolls sideways on the ordinary wheel: most mice have no horizontal one.
    private void OnWheel(object sender, MouseWheelEventArgs e)
    {
        if (_viewModel.IsVertical)
        {
            return;
        }

        Scroll.ScrollToHorizontalOffset(PaneLayout.Scroll(e.Delta, Scroll.HorizontalOffset));
        e.Handled = true;
    }
}
