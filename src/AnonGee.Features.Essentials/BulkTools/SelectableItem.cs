using AnonGee.Core.Text;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AnonGee.Features.Essentials.BulkTools;

/// <summary>One row of a check list: an element plus whether the user ticked it.</summary>
public sealed partial class SelectableItem : ObservableObject
{
    /// <summary>Creates a row for <paramref name="item"/>, unticked.</summary>
    public SelectableItem(NamedItem item) => Item = item ?? throw new ArgumentNullException(nameof(item));

    /// <summary>The element.</summary>
    public NamedItem Item { get; }

    /// <summary>The element name, for binding.</summary>
    public string Name => Item.Name;

    /// <summary>Whether the row is ticked.</summary>
    [ObservableProperty]
    private bool _isChecked;
}
