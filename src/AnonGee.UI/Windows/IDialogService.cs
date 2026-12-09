namespace AnonGee.UI.Windows;

/// <summary>Questions a view model asks the user, behind an interface so view models stay testable.</summary>
public interface IDialogService
{
    /// <summary>Asks a yes/no question with a warning icon. True means yes.</summary>
    bool ConfirmWarning(string title, string message);
}
