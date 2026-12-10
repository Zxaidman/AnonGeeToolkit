using AnonGee.Core.Results;
using AnonGee.UI.Dialogs;

namespace AnonGee.UI.Windows;

/// <summary>
/// Every question or message a tool shows, behind one interface so view models and
/// commands stay testable and every dialog shares the theme.
/// </summary>
/// <remarks>
/// All methods are modal and must be called on Revit's UI thread (commands and view
/// models already are). Dialogs are owned by the focused AnonGee window, else by Revit.
/// </remarks>
public interface IDialogService
{
    /// <summary>Shows a message with one OK button.</summary>
    void Alert(string title, string message, MessageKind kind = MessageKind.Info);

    /// <summary>Asks a yes/no question. True means the user chose <paramref name="confirmText"/>.</summary>
    bool Confirm(string title, string message, string confirmText = "OK", MessageKind kind = MessageKind.Info);

    /// <summary>Asks a yes/no question with a warning accent, defaulting to No. True means yes.</summary>
    bool ConfirmWarning(string title, string message);

    /// <summary>
    /// Offers a few large choices (pyRevit's <c>CommandSwitchWindow</c>).
    /// </summary>
    /// <returns>The index of the chosen option, or -1 when the user closed the dialog.</returns>
    int Choose(string title, string message, IReadOnlyList<string> options);

    /// <summary>Shows a pick list.</summary>
    /// <returns>The picked values, or null when the user cancelled.</returns>
    IReadOnlyList<T>? Pick<T>(PickListRequest<T> request);

    /// <summary>Shows what a run did: headline, facts, details, failures; with Copy.</summary>
    void ShowReport(RunReport report);

    /// <summary>Asks for a file to open.</summary>
    /// <param name="title">Dialog title.</param>
    /// <param name="filter">Win32 filter, for example "Excel workbook|*.xlsx;*.xlsm".</param>
    /// <param name="initialDirectory">Folder to start in, if any.</param>
    /// <returns>The full path, or null when cancelled.</returns>
    string? OpenFile(string title, string filter, string? initialDirectory = null);

    /// <summary>Asks where to save a file.</summary>
    /// <returns>The full path, or null when cancelled.</returns>
    string? SaveFile(string title, string filter, string defaultFileName, string? initialDirectory = null);

    /// <summary>Asks for a folder.</summary>
    /// <returns>The full path, or null when cancelled.</returns>
    string? PickFolder(string title, string? initialDirectory = null);
}
