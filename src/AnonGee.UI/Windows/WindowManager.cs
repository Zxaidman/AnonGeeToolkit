using System.Windows;
using System.Windows.Interop;
using AnonGee.Core.Diagnostics;

namespace AnonGee.UI.Windows;

/// <summary>
/// Default <see cref="IWindowManager"/>: modeless windows on Revit's UI thread,
/// owned by Revit's main window so they minimise with it and stay above it.
/// </summary>
/// <remarks>
/// Windows run on the thread that opened them, which is Revit's UI thread. There is
/// deliberately no second UI thread: it would need its own dispatcher, duplicate
/// theme resources, and make every model call cross threads twice.
/// </remarks>
public sealed class WindowManager : IWindowManager
{
    private readonly IOwnerWindowProvider _owner;
    private readonly Dictionary<string, Window> _open = new(StringComparer.Ordinal);

    /// <summary>Creates the manager.</summary>
    public WindowManager(IOwnerWindowProvider owner) =>
        _owner = owner ?? throw new ArgumentNullException(nameof(owner));

    /// <inheritdoc />
    public void ShowSingle<TWindow>(string key, Func<TWindow> create)
        where TWindow : Window
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentNullException.ThrowIfNull(create);

        if (_open.TryGetValue(key, out var existing))
        {
            if (existing.WindowState == WindowState.Minimized)
            {
                existing.WindowState = WindowState.Normal;
            }

            existing.Activate();
            return;
        }

        var window = create();
        var handle = _owner.OwnerHandle;
        if (handle != IntPtr.Zero)
        {
            _ = new WindowInteropHelper(window) { Owner = handle };
        }

        window.Closed += (_, _) => _open.Remove(key);
        _open[key] = window;
        FileLog.Info($"Open window {key}");
        window.Show();
    }

    /// <inheritdoc />
    public Window? ActiveWindow => _open.Values.FirstOrDefault(w => w.IsActive);

    /// <inheritdoc />
    public void CloseAll()
    {
        foreach (var window in _open.Values.ToList())
        {
            window.Close();
        }
    }
}
