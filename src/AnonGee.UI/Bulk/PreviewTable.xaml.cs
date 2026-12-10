using System.Windows;

namespace AnonGee.UI.Bulk;

/// <summary>The before/after table of the Bulk tools; rows are <see cref="AnonGee.Core.Bulk.PreviewRow"/>.</summary>
public partial class PreviewTable
{
    /// <summary>Header of the name column.</summary>
    public static readonly DependencyProperty NameHeaderProperty =
        DependencyProperty.Register(nameof(NameHeader), typeof(string), typeof(PreviewTable), new PropertyMetadata("Name", OnHeaderChanged));

    /// <summary>Header of the current-value column.</summary>
    public static readonly DependencyProperty BeforeHeaderProperty =
        DependencyProperty.Register(nameof(BeforeHeader), typeof(string), typeof(PreviewTable), new PropertyMetadata("Now", OnHeaderChanged));

    /// <summary>Header of the new-value column.</summary>
    public static readonly DependencyProperty AfterHeaderProperty =
        DependencyProperty.Register(nameof(AfterHeader), typeof(string), typeof(PreviewTable), new PropertyMetadata("After", OnHeaderChanged));

    /// <summary>Creates the control.</summary>
    public PreviewTable() => InitializeComponent();

    /// <summary>Header of the name column.</summary>
    public string NameHeader
    {
        get => (string)GetValue(NameHeaderProperty);
        set => SetValue(NameHeaderProperty, value);
    }

    /// <summary>Header of the current-value column.</summary>
    public string BeforeHeader
    {
        get => (string)GetValue(BeforeHeaderProperty);
        set => SetValue(BeforeHeaderProperty, value);
    }

    /// <summary>Header of the new-value column.</summary>
    public string AfterHeader
    {
        get => (string)GetValue(AfterHeaderProperty);
        set => SetValue(AfterHeaderProperty, value);
    }

    // DataGrid columns are not in the visual tree, so their headers cannot bind to this
    // control; they are set here instead.
    private static void OnHeaderChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var table = (PreviewTable)d;
        var column = e.Property == NameHeaderProperty ? table.NameColumn
            : e.Property == BeforeHeaderProperty ? table.BeforeColumn
            : table.AfterColumn;
        if (column is not null)
        {
            column.Header = e.NewValue;
        }
    }
}
