using System.Windows;

namespace AnonGee.UI.Bulk;

/// <summary>
/// The shared body of the Bulk windows, so each tool's XAML holds only its rule cards.
/// Set <see cref="Rules"/> to the cards and the preview headers to the tool's words.
/// </summary>
public partial class BulkWorkspace
{
    /// <summary>The middle column: the tool's rule cards.</summary>
    public static readonly DependencyProperty RulesProperty =
        DependencyProperty.Register(nameof(Rules), typeof(object), typeof(BulkWorkspace), new PropertyMetadata(null));

    /// <summary>Hint in the list's search box.</summary>
    public static readonly DependencyProperty SearchHintProperty =
        DependencyProperty.Register(nameof(SearchHint), typeof(string), typeof(BulkWorkspace), new PropertyMetadata("Search..."));

    /// <summary>Creates the control.</summary>
    public BulkWorkspace() => InitializeComponent();

    /// <summary>The middle column: the tool's rule cards.</summary>
    public object? Rules
    {
        get => GetValue(RulesProperty);
        set => SetValue(RulesProperty, value);
    }

    /// <summary>Hint in the list's search box.</summary>
    public string SearchHint
    {
        get => (string)GetValue(SearchHintProperty);
        set => SetValue(SearchHintProperty, value);
    }

    /// <summary>Header of the preview's current-value column.</summary>
    public string BeforeHeader
    {
        get => Table.BeforeHeader;
        set => Table.BeforeHeader = value;
    }

    /// <summary>Header of the preview's new-value column.</summary>
    public string AfterHeader
    {
        get => Table.AfterHeader;
        set => Table.AfterHeader = value;
    }
}
