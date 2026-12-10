using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using AnonGee.Features.Structural.Resources;
using AnonGee.UI.Status;

namespace AnonGee.Features.Structural.AutoLevel;

/// <summary>
/// Auto Level Manager window. Behaviour is in <see cref="AutoLevelViewModel"/>; this file only
/// keeps the table's selection, inline edits and the stack drawing in step with it, which
/// DataGrid cannot do through bindings alone.
/// </summary>
public partial class AutoLevelWindow
{
    private readonly AutoLevelViewModel _viewModel;
    private bool _syncing;

    /// <summary>Creates the window and starts reading the model's levels.</summary>
    public AutoLevelWindow(AutoLevelViewModel viewModel, string iconKey)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        DataContext = viewModel;
        Icon = ToolIcons.Load(iconKey, 32);
        Stack.Host = viewModel;
        Stack.LevelDoubleClicked += OnStackDoubleClicked;
        viewModel.StackFitRequested += (_, _) => Stack.Fit();
        viewModel.PropertyChanged += OnViewModelChanged;
        PreviewKeyDown += OnPreviewKeyDown;
        Loaded += async (_, _) => await viewModel.LoadCommand.ExecuteAsync(null).ConfigureAwait(true);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void OnZoomIn(object sender, RoutedEventArgs e) => Stack.ZoomIn();

    private void OnZoomOut(object sender, RoutedEventArgs e) => Stack.ZoomOut();

    private void OnZoomFit(object sender, RoutedEventArgs e)
    {
        Stack.Fit();
        _viewModel.Status = StatusMessage.Info("Showing the whole stack.");
    }

    /// <summary>Rows rebuilt or ticks changed in the view model: mirror them in the grid.</summary>
    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(AutoLevelViewModel.TickVersion))
        {
            // After the binding has swapped ItemsSource, so the grid holds the new items.
            Dispatcher.BeginInvoke(DispatcherPriority.DataBind, SyncGridSelection);
        }
    }

    private void SyncGridSelection()
    {
        if (LevelGrid.IsKeyboardFocusWithin && IsEditing())
        {
            return;
        }

        _syncing = true;
        try
        {
            LevelGrid.SelectedItems.Clear();
            foreach (var item in _viewModel.Rows.Where(r => r.IsChecked))
            {
                LevelGrid.SelectedItems.Add(item);
            }
        }
        finally
        {
            _syncing = false;
        }
    }

    private bool IsEditing() =>
        ((IEditableCollectionView)LevelGrid.Items).IsEditingItem;

    private void OnGridSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || !ReferenceEquals(e.OriginalSource, LevelGrid))
        {
            return;
        }

        _viewModel.SetTicked(LevelGrid.SelectedItems.OfType<LevelRowItem>().ToList());
    }

    /// <summary>
    /// Inline edits go to the plan, not through the binding. The table is rebuilt once the grid
    /// has finished its own edit: swapping ItemsSource mid-edit throws.
    /// </summary>
    private void OnCellEditEnding(object? sender, DataGridCellEditEndingEventArgs e)
    {
        if (e.EditAction != DataGridEditAction.Commit || e.Row.Item is not LevelRowItem item || e.EditingElement is not TextBox box)
        {
            return;
        }

        LevelColumn? column = e.Column == NameColumn ? LevelColumn.Name
            : e.Column == ElevationColumn ? LevelColumn.Elevation
            : e.Column == GapColumn ? LevelColumn.Gap
            : null;
        if (column is not { } which)
        {
            return;
        }

        _viewModel.CommitEdit(item, which, box.Text);
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            LevelGrid.CommitEdit(DataGridEditingUnit.Row, true);
            _viewModel.Refresh();
        });
    }

    /// <summary>
    /// A double-click in the drawing edits the name in the table rather than floating an editor
    /// over the drawing: one editing path, one set of validation rules.
    /// </summary>
    private void OnStackDoubleClicked(object? sender, LevelRowItem item)
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            if (!LevelGrid.Items.Contains(item))
            {
                return;
            }

            LevelGrid.ScrollIntoView(item);
            LevelGrid.CurrentCell = new DataGridCellInfo(item, NameColumn);
            LevelGrid.Focus();
            LevelGrid.BeginEdit();
            _viewModel.Status = StatusMessage.Info($"Editing \"{item.Name}\" — press Enter to keep it.");
        });
    }

    /// <summary>Ctrl+Z / Ctrl+Y step the staged history, except while typing in a box.</summary>
    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control || Keyboard.FocusedElement is TextBox)
        {
            return;
        }

        if (e.Key == Key.Z && _viewModel.UndoCommand.CanExecute(null))
        {
            _viewModel.UndoCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Y && _viewModel.RedoCommand.CanExecute(null))
        {
            _viewModel.RedoCommand.Execute(null);
            e.Handled = true;
        }
    }
}
