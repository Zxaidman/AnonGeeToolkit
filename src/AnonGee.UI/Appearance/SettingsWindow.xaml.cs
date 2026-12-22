using System.Windows;

namespace AnonGee.UI.Appearance;

/// <summary>The add-in's settings window. Behaviour is in <see cref="SettingsViewModel"/>.</summary>
public partial class SettingsWindow
{
    /// <summary>Creates the window.</summary>
    public SettingsWindow(SettingsViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close(); // IsCancel only closes dialogs.
}
