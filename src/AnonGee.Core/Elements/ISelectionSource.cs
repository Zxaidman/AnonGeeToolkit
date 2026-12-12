namespace AnonGee.Core.Elements;

/// <summary>
/// Reads what the user has selected in the host app, as element ids. Lets a window offer
/// "From Revit selection" without knowing about Revit.
/// </summary>
public interface ISelectionSource
{
    /// <summary>The ids of the selected elements in the active model; empty when nothing is selected.</summary>
    Task<IReadOnlySet<long>> ReadAsync();
}
