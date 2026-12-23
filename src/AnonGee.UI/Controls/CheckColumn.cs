using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;

namespace AnonGee.UI.Controls;

/// <summary>
/// The tick column of a table. Every table that lets the user tick rows uses it, so the box
/// always has the same clear space around it, whatever the table is squeezed to, and one click
/// is enough (WPF's own check box column needs two).
/// </summary>
/// <remarks>
/// <c>&lt;ctl:CheckColumn Checked="{Binding IsChecked}" Enabled="{Binding CanTick}" RowName="{Binding Name}"/&gt;</c>.
/// Leave the grid's <c>IsReadOnly</c> as it is: the box works either way.
/// </remarks>
public sealed class CheckColumn : DataGridColumn
{
    /// <summary>Column width: a 16 DIP box with 12 on both sides.</summary>
    public const double ColumnWidth = 40;

    /// <summary>Creates the column at its one fixed width.</summary>
    public CheckColumn()
    {
        Width = new DataGridLength(ColumnWidth);
        MinWidth = MaxWidth = ColumnWidth;
        CanUserResize = false;
        CanUserSort = false;
        IsReadOnly = true; // the grid must not open an editor over the box
    }

    /// <summary>What the box ticks (two-way).</summary>
    public BindingBase? Checked { get; set; }

    /// <summary>Whether the row can be ticked; always, when not set.</summary>
    public BindingBase? Enabled { get; set; }

    /// <summary>What the row is called, for screen readers.</summary>
    public BindingBase? RowName { get; set; }

    /// <inheritdoc/>
    protected override FrameworkElement GenerateElement(DataGridCell cell, object dataItem)
    {
        var box = new CheckBox { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        Bind(box, ToggleButton.IsCheckedProperty, Checked);
        Bind(box, UIElement.IsEnabledProperty, Enabled);
        Bind(box, AutomationProperties.NameProperty, RowName);
        return box;
    }

    /// <inheritdoc/>
    protected override FrameworkElement GenerateEditingElement(DataGridCell cell, object dataItem) => GenerateElement(cell, dataItem);

    private static void Bind(CheckBox box, DependencyProperty property, BindingBase? binding)
    {
        if (binding is not null)
        {
            BindingOperations.SetBinding(box, property, binding);
        }
    }
}
