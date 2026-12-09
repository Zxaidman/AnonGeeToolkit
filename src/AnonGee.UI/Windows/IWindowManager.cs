using System.Windows;

namespace AnonGee.UI.Windows;

/// <summary>Opens tool windows modelessly, one instance per tool.</summary>
public interface IWindowManager
{
    /// <summary>
    /// Shows the window of type <typeparamref name="TWindow"/> for <paramref name="key"/>,
    /// creating it with <paramref name="create"/> the first time. A second click on the
    /// same ribbon button brings the open window to the front instead of opening another.
    /// </summary>
    /// <param name="key">One key per tool, for example "BulkDelete.LineStyle".</param>
    /// <param name="create">Builds the window; called only when none is open.</param>
    void ShowSingle<TWindow>(string key, Func<TWindow> create)
        where TWindow : Window;

    /// <summary>The tool window that has focus, if any. Owner for message boxes.</summary>
    Window? ActiveWindow { get; }

    /// <summary>Closes every open tool window (on shutdown).</summary>
    void CloseAll();
}
