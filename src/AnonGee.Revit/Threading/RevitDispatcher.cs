using System.Collections.Concurrent;
using AnonGee.Core.Diagnostics;
using Autodesk.Revit.UI;

namespace AnonGee.Revit.Threading;

/// <summary>
/// One <see cref="ExternalEvent"/> draining an ordered queue of work items.
/// </summary>
/// <remarks>
/// <para>
/// Why one shared queue: every window awaits the same handler, so work runs in the
/// order it was asked for, exceptions travel back to the caller that asked, and
/// there is one place to log failures. Raising the event again while it is pending
/// is harmless; Revit coalesces the raises and <see cref="Execute"/> drains all items.
/// </para>
/// <para>
/// Must be constructed in a valid API context (<c>OnStartup</c> or a command), which
/// is a Revit rule for <c>ExternalEvent.Create</c>.
/// </para>
/// </remarks>
public sealed class RevitDispatcher : IRevitDispatcher, IExternalEventHandler, IDisposable
{
    private readonly ConcurrentQueue<Action<UIApplication>> _items = new();
    private readonly ExternalEvent _event;

    /// <summary>Creates the queue and its external event.</summary>
    public RevitDispatcher() => _event = ExternalEvent.Create(this);

    /// <inheritdoc />
    public Task<T> RunAsync<T>(Func<UIApplication, T> work, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(work);

        // RunContinuationsAsynchronously: the awaiting view model must not resume
        // inside Execute, where it would run while Revit is still in API mode.
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (cancellationToken.IsCancellationRequested)
        {
            completion.SetCanceled(cancellationToken);
            return completion.Task;
        }

        var registration = cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
        _items.Enqueue(app =>
        {
            using (registration)
            {
                if (completion.Task.IsCompleted)
                {
                    return; // Cancelled while it waited in the queue.
                }

                try
                {
                    completion.TrySetResult(work(app));
                }
#pragma warning disable CA1031 // Any failure belongs to the caller, not to Revit.
                catch (Exception ex)
#pragma warning restore CA1031
                {
                    FileLog.Error("Queued Revit work failed", ex);
                    completion.TrySetException(ex);
                }
            }
        });

        var request = _event.Raise();
        if (request is ExternalEventRequest.Denied or ExternalEventRequest.TimedOut)
        {
            // Accepted/Pending both mean the work will run. Denied happens only if
            // the event was disposed; report it instead of waiting forever.
            FileLog.Error($"ExternalEvent.Raise returned {request}");
            completion.TrySetException(new InvalidOperationException($"Revit did not accept the request ({request})."));
        }

        return completion.Task;
    }

    /// <inheritdoc />
    public Task RunAsync(Action<UIApplication> work, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(work);
        return RunAsync<bool>(app =>
        {
            work(app);
            return true;
        }, cancellationToken);
    }

    /// <inheritdoc />
    public void Execute(UIApplication app)
    {
        while (_items.TryDequeue(out var item))
        {
            item(app);
        }
    }

    /// <inheritdoc />
    public string GetName() => "AnonGee dispatcher";

    /// <inheritdoc />
    public void Dispose() => _event.Dispose();
}
