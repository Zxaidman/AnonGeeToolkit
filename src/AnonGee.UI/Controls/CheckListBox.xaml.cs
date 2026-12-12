using System.Windows;

namespace AnonGee.UI.Controls;

/// <summary>The view for <see cref="Lists.CheckList{T}"/>. Styles come from the hosting window's theme.</summary>
public partial class CheckListBox
{
    /// <summary>Placeholder text in the search box.</summary>
    public static readonly DependencyProperty SearchHintProperty =
        DependencyProperty.Register(nameof(SearchHint), typeof(string), typeof(CheckListBox), new PropertyMetadata("Search..."));

    /// <summary>Extra buttons after All / None, such as "From Revit selection".</summary>
    public static readonly DependencyProperty ExtraButtonsProperty =
        DependencyProperty.Register(nameof(ExtraButtons), typeof(object), typeof(CheckListBox), new PropertyMetadata(null));

    /// <summary>Creates the control.</summary>
    public CheckListBox() => InitializeComponent();

    /// <inheritdoc cref="SearchHintProperty"/>
    public string SearchHint
    {
        get => (string)GetValue(SearchHintProperty);
        set => SetValue(SearchHintProperty, value);
    }

    /// <inheritdoc cref="ExtraButtonsProperty"/>
    public object? ExtraButtons
    {
        get => GetValue(ExtraButtonsProperty);
        set => SetValue(ExtraButtonsProperty, value);
    }
}
