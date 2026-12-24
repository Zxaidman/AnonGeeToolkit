using System.Windows;

namespace AnonGee.UI.Bulk;

/// <summary>
/// The shared body of the Bulk windows, so each tool's XAML holds only its rule cards.
/// Set <see cref="Rules"/> to the cards and the preview headers to the tool's words.
/// </summary>
public partial class BulkWorkspace
{
    // Step 3 always keeps its title, the table header and three rows.
    private const double PreviewRoom = 152;

    /// <summary>Step 2: the tool's rule cards.</summary>
    public static readonly DependencyProperty RulesProperty =
        DependencyProperty.Register(nameof(Rules), typeof(object), typeof(BulkWorkspace), new PropertyMetadata(null));

    /// <summary>Header of step 2, in the tool's words: "Set numbers".</summary>
    public static readonly DependencyProperty RulesHeaderProperty =
        DependencyProperty.Register(nameof(RulesHeader), typeof(string), typeof(BulkWorkspace), new PropertyMetadata("Choose how"));

    /// <summary>Hint in the list's search box.</summary>
    public static readonly DependencyProperty SearchHintProperty =
        DependencyProperty.Register(nameof(SearchHint), typeof(string), typeof(BulkWorkspace), new PropertyMetadata("Search..."));

    /// <summary>Step 1: a filter above the list, such as "Only where ..."; none by default.</summary>
    public static readonly DependencyProperty ListFilterProperty =
        DependencyProperty.Register(nameof(ListFilter), typeof(object), typeof(BulkWorkspace), new PropertyMetadata(null));

    /// <summary>Step 1: buttons after "Use Revit selection", such as "Show in Revit"; none by default.</summary>
    public static readonly DependencyProperty ListButtonsProperty =
        DependencyProperty.Register(nameof(ListButtons), typeof(object), typeof(BulkWorkspace), new PropertyMetadata(null));

    /// <summary>Creates the control.</summary>
    public BulkWorkspace() => InitializeComponent();

    /// <summary>Step 2: the tool's rule cards.</summary>
    public object? Rules
    {
        get => GetValue(RulesProperty);
        set => SetValue(RulesProperty, value);
    }

    /// <inheritdoc cref="RulesHeaderProperty"/>
    public string RulesHeader
    {
        get => (string)GetValue(RulesHeaderProperty);
        set => SetValue(RulesHeaderProperty, value);
    }

    /// <inheritdoc cref="ListFilterProperty"/>
    public object? ListFilter
    {
        get => GetValue(ListFilterProperty);
        set => SetValue(ListFilterProperty, value);
    }

    /// <inheritdoc cref="ListButtonsProperty"/>
    public object? ListButtons
    {
        get => GetValue(ListButtonsProperty);
        set => SetValue(ListButtonsProperty, value);
    }

    /// <summary>Hint in the list's search box.</summary>
    public string SearchHint
    {
        get => (string)GetValue(SearchHintProperty);
        set => SetValue(SearchHintProperty, value);
    }

    private void OnRightSideSizeChanged(object sender, SizeChangedEventArgs e) =>
        RulesStep.MaxHeight = Math.Max(0, e.NewSize.Height - PreviewRoom);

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
