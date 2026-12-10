using System.Collections.ObjectModel;
using System.Windows;
using AnonGee.Core.Filters;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AnonGee.Features.Filters.FilterViewManager;

/// <summary>A view in the picker.</summary>
public sealed partial class ViewPickRow : ObservableObject
{
    private readonly Action _changed;

    /// <summary>Creates a row.</summary>
    public ViewPickRow(ViewEntry entry, Action changed)
    {
        Entry = entry ?? throw new ArgumentNullException(nameof(entry));
        _changed = changed;
    }

    /// <summary>The view.</summary>
    public ViewEntry Entry { get; }

    /// <summary>Why it cannot be isolated, or "".</summary>
    public string Note => Entry.Usable ? string.Empty : $"cannot be isolated -- {Entry.Why}";

    /// <summary>Ticked.</summary>
    [ObservableProperty]
    private bool _isChecked;

    partial void OnIsCheckedChanged(bool value) => _changed();
}

/// <summary>The view picker's state: the rows, the search, the count.</summary>
public sealed partial class ViewPickerModel : ObservableObject
{
    /// <summary>Creates the picker over <paramref name="views"/>.</summary>
    public ViewPickerModel(IReadOnlyList<ViewEntry> views, string heading)
    {
        ArgumentNullException.ThrowIfNull(views);
        Heading = heading;
        All = views.Select(v => new ViewPickRow(v, () => OnPropertyChanged(nameof(CountText)))).ToList();
        Rebuild();
    }

    /// <summary>"Isolating 'Big walls'".</summary>
    public string Heading { get; }

    /// <summary>Every view.</summary>
    public IReadOnlyList<ViewPickRow> All { get; }

    /// <summary>The views the search lets through.</summary>
    public ObservableCollection<ViewPickRow> Shown { get; } = [];

    /// <summary>"3 of 41 ticked".</summary>
    public string CountText => $"{All.Count(r => r.IsChecked)} of {All.Count} ticked";

    /// <summary>Narrows the list.</summary>
    [ObservableProperty]
    private string _search = string.Empty;

    partial void OnSearchChanged(string value) => Rebuild();

    private void Rebuild()
    {
        var needle = FilterNames.Key(Search);
        Shown.Clear();
        foreach (var row in All.Where(r => needle.Length == 0 || FilterNames.Key(r.Entry.Label).Contains(needle, StringComparison.Ordinal)))
        {
            Shown.Add(row);
        }
    }
}

/// <summary>Picks the views for a multi-view isolate.</summary>
public partial class ViewPickerWindow
{
    private readonly ViewPickerModel _model;

    /// <summary>Creates the picker.</summary>
    public ViewPickerWindow(IReadOnlyList<ViewEntry> views, string heading)
    {
        InitializeComponent();
        _model = new ViewPickerModel(views, heading);
        DataContext = _model;
    }

    /// <summary>The ids ticked (usable views only).</summary>
    public IReadOnlyList<long> Chosen => _model.All.Where(r => r.IsChecked && r.Entry.Usable).Select(r => r.Entry.Id).ToList();

    private void OnAll(object sender, RoutedEventArgs e)
    {
        foreach (var row in _model.Shown.Where(r => r.Entry.Usable))
        {
            row.IsChecked = true;
        }
    }

    private void OnNone(object sender, RoutedEventArgs e)
    {
        foreach (var row in _model.Shown)
        {
            row.IsChecked = false;
        }
    }

    private void OnApply(object sender, RoutedEventArgs e) => DialogResult = true;
}
