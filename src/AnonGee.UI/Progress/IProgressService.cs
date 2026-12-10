namespace AnonGee.UI.Progress;

/// <summary>Shows a progress window around work that runs inside Revit's API context.</summary>
/// <remarks>
/// The work runs synchronously on Revit's UI thread (the only thread that may use the API).
/// The window stays responsive because each report briefly lets WPF render and handle the
/// Cancel button; reports are throttled so this costs almost nothing.
/// </remarks>
public interface IProgressService
{
    /// <summary>Runs <paramref name="work"/> with a progress window titled <paramref name="title"/>.</summary>
    /// <param name="title">Window title (the tool name).</param>
    /// <param name="work">The work. Throw <see cref="OperationCanceledException"/> (via the token) to stop.</param>
    /// <param name="showAfterItems">Only show the window when the total is at least this many items; smaller runs stay silent.</param>
    T Run<T>(string title, Func<IProgressScope, T> work, int showAfterItems = 0);
}
