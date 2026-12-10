using System.Collections.ObjectModel;
using AnonGee.UI.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnonGee.Features.Rebar.BbsGenerator;

/// <summary>Edits one ordered list of candidate parameter names (the BBS Generator's "Edit" buttons).</summary>
public interface IParameterListEditor
{
    /// <summary>Shows the editor modally.</summary>
    /// <param name="title">What the list is for ("Bar Mark").</param>
    /// <param name="current">The list now, in priority order.</param>
    /// <param name="available">Parameter names found on the model's rebar.</param>
    /// <returns>The new list, or null when the user cancelled.</returns>
    IReadOnlyList<string>? Edit(string title, IReadOnlyList<string> current, IReadOnlyList<string> available);
}

/// <summary>Shows <see cref="ParameterListWindow"/> owned by the active AnonGee window.</summary>
public sealed class ParameterListEditor : IParameterListEditor
{
    private readonly IWindowManager _windows;

    /// <summary>Creates the editor.</summary>
    public ParameterListEditor(IWindowManager windows) =>
        _windows = windows ?? throw new ArgumentNullException(nameof(windows));

    /// <inheritdoc />
    public IReadOnlyList<string>? Edit(string title, IReadOnlyList<string> current, IReadOnlyList<string> available)
    {
        var viewModel = new ParameterListViewModel(title, current, available);
        var window = new ParameterListWindow(viewModel);
        if (_windows.ActiveWindow is { } owner)
        {
            window.Owner = owner;
        }

        return window.ShowDialog() == true ? viewModel.Items.ToList() : null;
    }
}

/// <summary>The parameter list editor: add from the model or by name, reorder, remove.</summary>
public sealed partial class ParameterListViewModel : ObservableObject
{
    /// <summary>Creates the editor state.</summary>
    public ParameterListViewModel(string title, IReadOnlyList<string> current, IReadOnlyList<string> available)
    {
        ArgumentNullException.ThrowIfNull(current);
        Title = $"Edit {title} Parameters";
        Items = new ObservableCollection<string>(current);
        Available = available ?? throw new ArgumentNullException(nameof(available));
        Items.CollectionChanged += (_, _) => NotifyMoves();
    }

    /// <summary>Window title.</summary>
    public string Title { get; }

    /// <summary>The list, highest priority first.</summary>
    public ObservableCollection<string> Items { get; }

    /// <summary>Parameter names on the model's rebar.</summary>
    public IReadOnlyList<string> Available { get; }

    /// <summary>The model parameter to add.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddAvailableCommand))]
    private string? _selectedAvailable;

    /// <summary>A typed name to add (for parameters no sample rebar has, or built-in names).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddTypedCommand))]
    private string _typedName = string.Empty;

    /// <summary>The selected list row.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(MoveUpCommand), nameof(MoveDownCommand), nameof(RemoveCommand))]
    private string? _selectedItem;

    private bool CanAddAvailable() => !string.IsNullOrWhiteSpace(SelectedAvailable);

    /// <summary>Adds the chosen model parameter.</summary>
    [RelayCommand(CanExecute = nameof(CanAddAvailable))]
    private void AddAvailable() => Add(SelectedAvailable);

    private bool CanAddTyped() => !string.IsNullOrWhiteSpace(TypedName);

    /// <summary>Adds the typed name.</summary>
    [RelayCommand(CanExecute = nameof(CanAddTyped))]
    private void AddTyped()
    {
        Add(TypedName);
        TypedName = string.Empty;
    }

    private bool CanMoveUp() => SelectedItem is not null && Items.IndexOf(SelectedItem) > 0;

    /// <summary>Raises the selected name's priority.</summary>
    [RelayCommand(CanExecute = nameof(CanMoveUp))]
    private void MoveUp() => Move(-1);

    private bool CanMoveDown() => SelectedItem is not null && Items.IndexOf(SelectedItem) is var i && i >= 0 && i < Items.Count - 1;

    /// <summary>Lowers the selected name's priority.</summary>
    [RelayCommand(CanExecute = nameof(CanMoveDown))]
    private void MoveDown() => Move(1);

    private bool CanRemove() => SelectedItem is not null;

    /// <summary>Removes the selected name.</summary>
    [RelayCommand(CanExecute = nameof(CanRemove))]
    private void Remove()
    {
        if (SelectedItem is { } item)
        {
            Items.Remove(item);
        }
    }

    private void Add(string? name)
    {
        // Commas separate names in the settings text, so a name cannot contain one.
        var clean = name?.Replace(",", string.Empty, StringComparison.Ordinal).Trim();
        if (!string.IsNullOrEmpty(clean) && !Items.Contains(clean))
        {
            Items.Add(clean);
            SelectedItem = clean;
        }
    }

    private void Move(int offset)
    {
        if (SelectedItem is not { } item)
        {
            return;
        }

        var index = Items.IndexOf(item);
        Items.Move(index, index + offset);
        SelectedItem = item;
    }

    private void NotifyMoves()
    {
        MoveUpCommand.NotifyCanExecuteChanged();
        MoveDownCommand.NotifyCanExecuteChanged();
    }
}
