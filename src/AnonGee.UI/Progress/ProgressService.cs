using System.Diagnostics;
using System.Windows.Interop;
using System.Windows.Threading;
using AnonGee.UI.Windows;

namespace AnonGee.UI.Progress;

/// <summary>Default <see cref="IProgressService"/>.</summary>
public sealed class ProgressService : IProgressService
{
    /// <summary>Minimum time between screen updates.</summary>
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMilliseconds(60);

    private readonly IOwnerWindowProvider _owner;
    private readonly IWindowManager _windows;

    /// <summary>Creates the service.</summary>
    public ProgressService(IOwnerWindowProvider owner, IWindowManager windows)
    {
        _owner = owner ?? throw new ArgumentNullException(nameof(owner));
        _windows = windows ?? throw new ArgumentNullException(nameof(windows));
    }

    /// <inheritdoc />
    public T Run<T>(string title, Func<IProgressScope, T> work, int showAfterItems = 0)
    {
        ArgumentNullException.ThrowIfNull(work);
        using var cancel = new CancellationTokenSource();
        using var scope = new WindowScope(this, title, cancel, showAfterItems);
        return work(scope);
    }

    private ProgressWindow Open(string title, CancellationTokenSource cancel)
    {
        var window = new ProgressWindow(title, cancel);
        var active = _windows.ActiveWindow;
        if (active is not null)
        {
            window.Owner = active;
        }
        else if (_owner.OwnerHandle != IntPtr.Zero)
        {
            _ = new WindowInteropHelper(window) { Owner = _owner.OwnerHandle };
        }

        window.Show();
        return window;
    }

    /// <summary>Lets WPF render and process input (the Cancel button) without leaving the API context.</summary>
    private static void Pump() =>
        Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background, new Action(static () => { }));

    private sealed class WindowScope : IProgressScope, IDisposable
    {
        private readonly ProgressService _service;
        private readonly string _title;
        private readonly CancellationTokenSource _cancel;
        private readonly int _showAfterItems;
        private readonly Stopwatch _sinceRefresh = Stopwatch.StartNew();
        private ProgressWindow? _window;
        private int _total;
        private int _done;

        public WindowScope(ProgressService service, string title, CancellationTokenSource cancel, int showAfterItems)
        {
            _service = service;
            _title = title;
            _cancel = cancel;
            _showAfterItems = showAfterItems;
            if (showAfterItems <= 0)
            {
                _window = service.Open(title, cancel);
                Pump();
            }
        }

        public CancellationToken CancellationToken => _cancel.Token;

        public void SetTotal(int total)
        {
            _total = Math.Max(0, total);
            if (_window is null && _total >= _showAfterItems && _showAfterItems > 0)
            {
                _window = _service.Open(_title, _cancel);
            }

            Refresh(null, force: true);
        }

        public void Report(int done, string? text = null)
        {
            _done = done;
            Refresh(text, force: false);
        }

        public void Advance(string? text = null) => Report(_done + 1, text);

        public void Dispose() => _window?.Finish();

        private void Refresh(string? text, bool force)
        {
            if (_window is null || (!force && _sinceRefresh.Elapsed < RefreshInterval))
            {
                return;
            }

            _sinceRefresh.Restart();
            _window.Show(_done, _total, text);
            Pump();
        }
    }
}
