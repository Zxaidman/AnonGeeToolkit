using CommunityToolkit.Mvvm.ComponentModel;

namespace AnonGee.UI.Lists;

/// <summary>One row of a check list: a value, its label, and whether the user ticked it.</summary>
/// <typeparam name="T">The value behind the row (an id, a record, a DTO; never a Revit object).</typeparam>
public sealed partial class SelectableItem<T> : ObservableObject
{
    /// <summary>Creates a row.</summary>
    public SelectableItem(T value, string label, string? detail = null, bool isChecked = false)
    {
        Value = value;
        Label = label ?? string.Empty;
        Detail = detail ?? string.Empty;
        _isChecked = isChecked;
    }

    /// <summary>The value behind the row.</summary>
    public T Value { get; }

    /// <summary>Main text.</summary>
    public string Label { get; }

    /// <summary>Secondary text (a count, a category); may be empty.</summary>
    public string Detail { get; }

    /// <summary>Whether the row is ticked.</summary>
    [ObservableProperty]
    private bool _isChecked;
}
