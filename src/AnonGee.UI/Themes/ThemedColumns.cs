using System.Collections.Specialized;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AnonGee.UI.Themes;

/// <summary>
/// Themes what a <see cref="DataGrid"/> style cannot reach: its columns. The DataGrid style in
/// Data.xaml turns it on, so tool XAML never names it.
/// </summary>
/// <remarks>
/// WPF's built-in columns bring their own hard-coded cell styles: text is cut mid-letter, and
/// the editor is a white system text box even in the dark palette. A column that sets its own
/// ElementStyle or EditingElementStyle keeps it.
/// <para>
/// When a table is short of room WPF first squeezes every fixed and Auto column down to its
/// MinWidth, 20 DIP by default, which cuts check boxes, tags and numbers in half. So every column
/// gets a real minimum here: its header, a readable width for text that stretches, and its widest
/// cell for an Auto column. What still does not fit scrolls sideways, and nothing is cut.
/// A column that sets its own MinWidth keeps it.
/// </para>
/// </remarks>
public static class ThemedColumns
{
    // Header cell padding (AG.Pad.Row, 8 + 8) plus room for the sort arrow.
    private const double HeaderRoom = 28;

    // The least a stretching column shrinks to: about 14 letters.
    private const double MinTextWidth = 110;

    // An Auto column grows with its widest cell up to here; a longer text ends in an ellipsis.
    private const double MaxAutoWidth = 260;

    // The minimum this class gave a column. A different MinWidth came from the window: leave it.
    private static readonly DependencyProperty GivenMinWidthProperty = DependencyProperty.RegisterAttached(
        "GivenMinWidth", typeof(double), typeof(ThemedColumns), new PropertyMetadata(double.NaN));

    /// <summary>Set by the DataGrid style.</summary>
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(ThemedColumns), new PropertyMetadata(false, OnIsEnabledChanged));

    /// <summary>True on a column whose editor draws no border, so the cell draws it.</summary>
    public static readonly DependencyProperty HasBareEditorProperty = DependencyProperty.RegisterAttached(
        "HasBareEditor", typeof(bool), typeof(ThemedColumns), new PropertyMetadata(false));

    /// <summary>Set to true on a text column that holds numbers: cells and header align right.</summary>
    public static readonly DependencyProperty IsNumberProperty = DependencyProperty.RegisterAttached(
        "IsNumber", typeof(bool), typeof(ThemedColumns), new PropertyMetadata(false));

    /// <inheritdoc cref="IsNumberProperty"/>
    public static bool GetIsNumber(DependencyObject element) => (bool)Required(element).GetValue(IsNumberProperty);

    /// <inheritdoc cref="IsNumberProperty"/>
    public static void SetIsNumber(DependencyObject element, bool value) => Required(element).SetValue(IsNumberProperty, value);

    /// <inheritdoc cref="IsEnabledProperty"/>
    public static bool GetIsEnabled(DependencyObject element) => (bool)Required(element).GetValue(IsEnabledProperty);

    /// <inheritdoc cref="IsEnabledProperty"/>
    public static void SetIsEnabled(DependencyObject element, bool value) => Required(element).SetValue(IsEnabledProperty, value);

    /// <inheritdoc cref="HasBareEditorProperty"/>
    public static bool GetHasBareEditor(DependencyObject element) => (bool)Required(element).GetValue(HasBareEditorProperty);

    /// <inheritdoc cref="HasBareEditorProperty"/>
    public static void SetHasBareEditor(DependencyObject element, bool value) => Required(element).SetValue(HasBareEditorProperty, value);

    private static DependencyObject Required(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element;
    }

    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not DataGrid grid || e.NewValue is not true)
        {
            return;
        }

        // The style can arrive before or after the columns, so handle both.
        foreach (var column in grid.Columns)
        {
            Apply(grid, column);
        }

        // Headers can still change until the grid is shown (PreviewTable names its columns per tool).
        grid.Loaded += (_, _) =>
        {
            foreach (var column in grid.Columns)
            {
                FitHeader(grid, column);
            }
        };

        // An Auto column only knows its width once its cells are measured. The minimum only ever
        // grows, so this settles at once and costs a comparison per column afterwards.
        grid.LayoutUpdated += (_, _) =>
        {
            foreach (var column in grid.Columns)
            {
                FitCells(column);
            }
        };

        grid.Columns.CollectionChanged += (_, change) =>
        {
            if (change.Action != NotifyCollectionChangedAction.Move)
            {
                foreach (var column in change.NewItems?.OfType<DataGridColumn>() ?? [])
                {
                    Apply(grid, column);
                }
            }
        };
    }

    private static void Apply(DataGrid grid, DataGridColumn column)
    {
        switch (column)
        {
            case DataGridCheckBoxColumn check:
                Style(grid, check, DataGridBoundColumn.ElementStyleProperty, "AG.CellCheckBox");
                Style(grid, check, DataGridBoundColumn.EditingElementStyleProperty, "AG.CellCheckBox");
                break;
            case DataGridTextColumn text:
                Style(grid, text, DataGridBoundColumn.ElementStyleProperty, GetIsNumber(text) ? "AG.CellNumber" : "AG.CellText");
                if (GetIsNumber(text))
                {
                    Style(grid, text, DataGridColumn.HeaderStyleProperty, "AG.NumberHeader");
                }

                if (Style(grid, text, DataGridBoundColumn.EditingElementStyleProperty, "AG.CellEditor"))
                {
                    SetHasBareEditor(text, true);
                }

                break;
            default:
                break;
        }

        FitHeader(grid, column);
    }

    private static void FitHeader(DataGrid grid, DataGridColumn column)
    {
        var width = column.Header is string { Length: > 0 } header ? Math.Ceiling(TextWidth(grid, header)) + HeaderRoom : 0;
        if (column.Width.IsStar)
        {
            width = Math.Max(width, MinTextWidth);
        }
        else if (column.Width.IsAbsolute)
        {
            width = Math.Max(width, column.Width.Value);
        }

        RaiseMinWidth(column, width);
    }

    private static void FitCells(DataGridColumn column)
    {
        var width = column.Width;
        if (width.IsAuto || width.IsSizeToCells)
        {
            RaiseMinWidth(column, Math.Min(width.DesiredValue, MaxAutoWidth)); // NaN until measured
        }
    }

    private static void RaiseMinWidth(DataGridColumn column, double width)
    {
        var given = (double)column.GetValue(GivenMinWidthProperty);
        var isOurs = IsUnset(column, DataGridColumn.MinWidthProperty) || column.MinWidth.Equals(given);
        if (isOurs && width > column.MinWidth + 0.5 && width <= column.MaxWidth)
        {
            column.SetValue(GivenMinWidthProperty, width);
            column.MinWidth = width;
        }
    }

    // Sets the style unless the column brought its own.
    private static bool Style(DataGrid grid, DataGridColumn column, DependencyProperty property, string key)
    {
        if (!IsUnset(column, property) || grid.TryFindResource(key) is not Style style)
        {
            return false;
        }

        column.SetValue(property, style);
        return true;
    }

    private static bool IsUnset(DependencyObject target, DependencyProperty property) =>
        target.ReadLocalValue(property) == DependencyProperty.UnsetValue;

    private static double TextWidth(DataGrid grid, string text) => new FormattedText(
        text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
        new Typeface(grid.FontFamily, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
        grid.FontSize, Brushes.Black, pixelsPerDip: 1).WidthIncludingTrailingWhitespace;
}
