using System.Runtime.InteropServices;
using System.Windows;
using AnonGee.UI.Status;

namespace AnonGee.UI.About;

/// <summary>The About window. What it shows is in <see cref="AboutViewModel"/>.</summary>
public partial class AboutWindow
{
    private readonly AboutViewModel _viewModel;

    /// <summary>Creates the window.</summary>
    public AboutWindow(AboutViewModel viewModel)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        DataContext = viewModel;
    }

    private void OnCopyClick(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(_viewModel.Details);
            _viewModel.Status = StatusMessage.Success("Copied");
        }
        catch (ExternalException)
        {
            _viewModel.Status = StatusMessage.Error("The clipboard is busy; try again.");
        }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close(); // IsCancel only closes dialogs.
}
