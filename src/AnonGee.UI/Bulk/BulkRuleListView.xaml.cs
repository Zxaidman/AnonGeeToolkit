using System.Windows;

namespace AnonGee.UI.Bulk;

/// <summary>Editor for a <see cref="BulkRuleList"/>.</summary>
public partial class BulkRuleListView
{
    /// <summary>Header of the target column: "Workset", "Template".</summary>
    public static readonly DependencyProperty TargetHeaderProperty =
        DependencyProperty.Register(nameof(TargetHeader), typeof(string), typeof(BulkRuleListView), new PropertyMetadata("Assign"));

    /// <summary>Creates the control.</summary>
    public BulkRuleListView() => InitializeComponent();

    /// <summary>Header of the target column.</summary>
    public string TargetHeader
    {
        get => (string)GetValue(TargetHeaderProperty);
        set => SetValue(TargetHeaderProperty, value);
    }
}
