namespace AnonGee.UI.Windows;

/// <summary>
/// A tool window's view model that keeps its choices (operation, values, options) for the next
/// time the window opens. <see cref="ToolWindow"/> calls <see cref="SaveChoices"/> when it closes.
/// </summary>
public interface IRemembersChoices
{
    /// <summary>Saves the current choices. Never throws: a failed save is logged.</summary>
    void SaveChoices();
}
