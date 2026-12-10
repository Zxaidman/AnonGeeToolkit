using Autodesk.Revit.UI;

namespace AnonGee.Revit.Threading;

/// <summary>
/// Runs work inside Revit's API context. The only way a modeless window reaches the model.
/// </summary>
/// <remarks>
/// Rules for callers (see docs/dev/csharp-addin.md):
/// <list type="bullet">
/// <item>Return plain data (ids, names, records), never a Revit object.</item>
/// <item>Open and close any transaction inside the delegate.</item>
/// <item>Do not block the UI thread waiting on the task; <c>await</c> it.</item>
/// </list>
/// </remarks>
public interface IRevitDispatcher
{
    /// <summary>Queues <paramref name="work"/> and completes with its result once Revit has run it.</summary>
    Task<T> RunAsync<T>(Func<UIApplication, T> work, CancellationToken cancellationToken = default);

    /// <summary>Queues <paramref name="work"/> and completes once Revit has run it.</summary>
    Task RunAsync(Action<UIApplication> work, CancellationToken cancellationToken = default);
}
