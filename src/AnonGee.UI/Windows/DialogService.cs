using System.Windows;

namespace AnonGee.UI.Windows;

/// <summary>Message boxes owned by the focused tool window.</summary>
/// <remarks>
/// Revit has no WPF <c>Application.Current</c>, so the owner comes from the window
/// manager, which knows every AnonGee window.
/// </remarks>
public sealed class DialogService : IDialogService
{
    private readonly IWindowManager _windows;

    /// <summary>Creates the service.</summary>
    public DialogService(IWindowManager windows) =>
        _windows = windows ?? throw new ArgumentNullException(nameof(windows));

    /// <inheritdoc />
    public bool ConfirmWarning(string title, string message)
    {
        var owner = _windows.ActiveWindow;
        var result = owner is null
            ? MessageBox.Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No)
            : MessageBox.Show(owner, message, title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        return result == MessageBoxResult.Yes;
    }
}
