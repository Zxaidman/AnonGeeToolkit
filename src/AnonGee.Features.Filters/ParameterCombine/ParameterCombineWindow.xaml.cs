using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AnonGee.Core.Filters.Combine;
using AnonGee.Features.Filters.Resources;

namespace AnonGee.Features.Filters.ParameterCombine;

/// <summary>
/// Parameter Combine window. The view model holds the behaviour; this file only does what
/// needs the formula box's caret: the {Parameter} suggestions and Insert.
/// </summary>
public partial class ParameterCombineWindow
{
    private readonly ParameterCombineViewModel _viewModel;

    /// <summary>Creates the window and reads the active view's categories.</summary>
    public ParameterCombineWindow(ParameterCombineViewModel viewModel, string iconKey)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        Icon = ToolIcons.Load(iconKey, 32);
        Loaded += async (_, _) => await viewModel.LoadCategoriesCommand.ExecuteAsync(null).ConfigureAwait(true);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    // Typing "{" opens the list of parameters; what follows narrows it.
    private void OnFormulaChanged(object sender, RoutedEventArgs e)
    {
        var token = ParameterCombination.OpenToken(FormulaBox.Text[..FormulaBox.CaretIndex]);
        var matches = token is null ? [] : _viewModel.Suggest(token);
        if (matches.Count == 0)
        {
            SuggestPopup.IsOpen = false;
            return;
        }

        SuggestList.ItemsSource = matches;
        SuggestList.SelectedIndex = 0;
        SuggestPopup.IsOpen = true;
    }

    private void OnFormulaKeyDown(object sender, KeyEventArgs e)
    {
        if (!SuggestPopup.IsOpen || SuggestList.Items.Count == 0)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Down:
                SuggestList.SelectedIndex = (SuggestList.SelectedIndex + 1) % SuggestList.Items.Count;
                SuggestList.ScrollIntoView(SuggestList.SelectedItem);
                e.Handled = true;
                break;
            case Key.Up:
                SuggestList.SelectedIndex = (SuggestList.SelectedIndex - 1 + SuggestList.Items.Count) % SuggestList.Items.Count;
                SuggestList.ScrollIntoView(SuggestList.SelectedItem);
                e.Handled = true;
                break;
            case Key.Enter or Key.Tab when SuggestList.SelectedItem is string chosen:
                Insert(chosen, replacePartial: true);
                e.Handled = true;
                break;
            case Key.Escape:
                SuggestPopup.IsOpen = false;
                e.Handled = true;
                break;
        }
    }

    private void OnSuggestDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (SuggestList.SelectedItem is string chosen)
        {
            Insert(chosen, replacePartial: true);
        }
    }

    private void OnInsertClick(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(_viewModel.SelectedSource))
        {
            Insert(_viewModel.SelectedSource, replacePartial: false);
        }
    }

    // Puts "{name}" at the caret, replacing the partial "{na" being typed when asked.
    private void Insert(string name, bool replacePartial)
    {
        var caret = FormulaBox.CaretIndex;
        var before = FormulaBox.Text[..caret];
        var after = FormulaBox.Text[caret..];
        if (replacePartial && ParameterCombination.OpenToken(before) is { } partial)
        {
            before = before[..^(partial.Length + 1)];
        }

        var token = "{" + name + "}";
        FormulaBox.Text = before + token + after;
        FormulaBox.CaretIndex = before.Length + token.Length;
        SuggestPopup.IsOpen = false;
        FormulaBox.Focus();
    }

    private void OnGridKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space && Grid.SelectedItems.Count > 0)
        {
            _viewModel.Toggle(Grid.SelectedItems.OfType<CombineRow>().ToList());
            e.Handled = true;
        }
    }
}
