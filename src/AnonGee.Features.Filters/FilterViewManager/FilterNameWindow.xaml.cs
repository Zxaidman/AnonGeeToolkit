using System.Windows;

namespace AnonGee.Features.Filters.FilterViewManager;

/// <summary>Confirms a view filter before it is created, and lets its name be changed.</summary>
public partial class FilterNameWindow
{
    /// <summary>Creates the dialog.</summary>
    public FilterNameWindow(string message, string name, string detail)
    {
        InitializeComponent();
        Message.Text = message;
        NameBox.Text = name;
        Detail.Text = detail;
        Loaded += (_, _) =>
        {
            NameBox.Focus();
            NameBox.SelectAll();
        };
    }

    /// <summary>The name as confirmed.</summary>
    public string FilterName => NameBox.Text;

    private void OnCreate(object sender, RoutedEventArgs e) => DialogResult = true;
}
