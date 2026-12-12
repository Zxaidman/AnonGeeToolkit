using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Windows.Data;
using AnonGee.Core.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnonGee.UI.Lists;

/// <summary>
/// A searchable, tickable list: the part every "pick some of these" screen shares
/// (Bulk Delete, Unjoin by Category, the generic pick-list dialog, filter pickers).
/// </summary>
/// <remarks>
/// Search matches the label and the detail, case-insensitively. All ticks only the rows the
/// search shows; None clears every row. <see cref="CountText"/> and <see cref="CheckedCount"/>
/// update live. Bind <see cref="View"/> to a ListBox and <see cref="SearchText"/> to a TextBox.
/// </remarks>
public sealed partial class CheckList<T> : ObservableObject
{
    private readonly ObservableCollection<SelectableItem<T>> _items = [];
    private Func<T, bool>? _where;

    /// <summary>Creates an empty list.</summary>
    public CheckList()
    {
        Items = new ReadOnlyObservableCollection<SelectableItem<T>>(_items);
        View = CollectionViewSource.GetDefaultView(_items);
        View.Filter = o => o is SelectableItem<T> row && Matches(row);
        _items.CollectionChanged += OnCollectionChanged;
    }

    /// <summary>Every row.</summary>
    public ReadOnlyObservableCollection<SelectableItem<T>> Items { get; }

    /// <summary>The rows the search lets through.</summary>
    public ICollectionView View { get; }

    /// <summary>Search text; filters as the user types.</summary>
    [ObservableProperty]
    private string _searchText = string.Empty;

    /// <summary>How many rows are ticked.</summary>
    public int CheckedCount => _items.Count(r => r.IsChecked);

    /// <summary>True when at least one row is ticked (a window's next step can open).</summary>
    public bool HasChecked => _items.Any(r => r.IsChecked);

    /// <summary>"3 of 12 selected".</summary>
    public string CountText => string.Format(CultureInfo.CurrentCulture, "{0} of {1} selected", CheckedCount, _items.Count);

    /// <summary>The ticked values, in list order.</summary>
    public IReadOnlyList<T> CheckedValues => _items.Where(r => r.IsChecked).Select(r => r.Value).ToList();

    /// <summary>Raised when any row is ticked or unticked, or rows are replaced.</summary>
    public event EventHandler? CheckedChanged;

    /// <summary>Replaces every row, sorted naturally by label unless <paramref name="keepOrder"/>.</summary>
    public void Reset(IEnumerable<SelectableItem<T>> rows, bool keepOrder = false)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var list = keepOrder ? rows.ToList() : rows.OrderBy(r => r.Label, NaturalComparer.Instance).ToList();
        // No DeferRefresh here: a CollectionView throws if its source changes while a
        // refresh is deferred, which left the list holding only the first row.
        foreach (var old in _items)
        {
            old.PropertyChanged -= OnRowChanged; // Clear() reports no OldItems.
        }

        _items.Clear();
        foreach (var row in list)
        {
            _items.Add(row);
        }

        OnCheckedChanged();
    }

    /// <summary>Ticks every row the search currently shows.</summary>
    [RelayCommand]
    private void SelectAll()
    {
        foreach (var row in View.Cast<SelectableItem<T>>().ToList())
        {
            row.IsChecked = true;
        }
    }

    /// <summary>Unticks every row, shown or not.</summary>
    [RelayCommand]
    private void SelectNone()
    {
        foreach (var row in _items)
        {
            row.IsChecked = false;
        }
    }

    /// <summary>
    /// Ticks exactly the rows <paramref name="isChecked"/> accepts, shown or not, and raises
    /// <see cref="CheckedChanged"/> once (not once per row).
    /// </summary>
    public void SetChecked(Func<T, bool> isChecked)
    {
        ArgumentNullException.ThrowIfNull(isChecked);
        _batching = true;
        try
        {
            foreach (var row in _items)
            {
                row.IsChecked = isChecked(row.Value);
            }
        }
        finally
        {
            _batching = false;
        }

        OnCheckedChanged();
    }

    private bool _batching;

    /// <summary>Flips every row the search shows.</summary>
    [RelayCommand]
    private void Invert()
    {
        foreach (var row in View.Cast<SelectableItem<T>>().ToList())
        {
            row.IsChecked = !row.IsChecked;
        }
    }

    /// <summary>
    /// An extra condition on top of the search, for a tool's own filter chips (for example
    /// "Revit links only"). Null shows every row the search lets through. Setting it refreshes the view.
    /// </summary>
    public Func<T, bool>? Where
    {
        get => _where;
        set
        {
            _where = value;
            View.Refresh();
        }
    }

    partial void OnSearchTextChanged(string value) => View.Refresh();

    private bool Matches(SelectableItem<T> row) =>
        (_where is null || _where(row.Value))
        && (SearchText.Length == 0
            || row.Label.Contains(SearchText, StringComparison.CurrentCultureIgnoreCase)
            || row.Detail.Contains(SearchText, StringComparison.CurrentCultureIgnoreCase));

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems is not null)
        {
            foreach (SelectableItem<T> row in e.NewItems)
            {
                row.PropertyChanged += OnRowChanged;
            }
        }

        if (e.OldItems is not null)
        {
            foreach (SelectableItem<T> row in e.OldItems)
            {
                row.PropertyChanged -= OnRowChanged;
            }
        }
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SelectableItem<T>.IsChecked) && !_batching)
        {
            OnCheckedChanged();
        }
    }

    private void OnCheckedChanged()
    {
        OnPropertyChanged(nameof(CheckedCount));
        OnPropertyChanged(nameof(HasChecked));
        OnPropertyChanged(nameof(CountText));
        CheckedChanged?.Invoke(this, EventArgs.Empty);
    }
}
