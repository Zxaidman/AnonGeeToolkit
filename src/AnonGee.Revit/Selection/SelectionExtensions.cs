using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;

namespace AnonGee.Revit.Selection;

/// <summary>
/// "Use the current selection, or ask the user to pick" in one call: the pattern almost every
/// AnonGee tool starts with.
/// </summary>
/// <remarks>
/// Picks must run in Revit's API context (a command's Execute, or the dispatcher). When the
/// user presses Esc Revit throws <see cref="Autodesk.Revit.Exceptions.OperationCanceledException"/>;
/// it is deliberately not caught here so <c>AnonGeeCommand</c> turns it into a quiet Cancelled.
/// </remarks>
public static class SelectionExtensions
{
    /// <summary>
    /// The selected elements that pass <paramref name="allow"/>; if none pass, prompts the user to
    /// pick some (filtered the same way) and returns those.
    /// </summary>
    /// <param name="uiDocument">The active UI document.</param>
    /// <param name="allow">Which elements the tool works on.</param>
    /// <param name="prompt">Status-bar prompt shown while picking.</param>
    public static IReadOnlyList<Element> SelectedOrPick(this UIDocument uiDocument, Func<Element, bool> allow, string prompt)
    {
        var selected = uiDocument.SelectedElements(allow);
        return selected.Count > 0 ? selected : uiDocument.PickElements(allow, prompt);
    }

    /// <summary>The currently selected elements that pass <paramref name="allow"/> (all of them when null).</summary>
    public static IReadOnlyList<Element> SelectedElements(this UIDocument uiDocument, Func<Element, bool>? allow = null)
    {
        ArgumentNullException.ThrowIfNull(uiDocument);
        var document = uiDocument.Document;
        return uiDocument.Selection.GetElementIds()
            .Select(document.GetElement)
            .Where(e => e is not null && (allow is null || allow(e)))
            .ToList();
    }

    /// <summary>Prompts for a multi-element pick (Finish / Cancel on the options bar).</summary>
    public static IReadOnlyList<Element> PickElements(this UIDocument uiDocument, Func<Element, bool> allow, string prompt)
    {
        ArgumentNullException.ThrowIfNull(uiDocument);
        var document = uiDocument.Document;
        return uiDocument.Selection
            .PickObjects(ObjectType.Element, new ElementPredicateFilter(allow), prompt)
            .Select(r => document.GetElement(r))
            .Where(e => e is not null)
            .ToList();
    }

    /// <summary>Prompts for one element.</summary>
    public static Element PickElement(this UIDocument uiDocument, Func<Element, bool> allow, string prompt)
    {
        ArgumentNullException.ThrowIfNull(uiDocument);
        var reference = uiDocument.Selection.PickObject(ObjectType.Element, new ElementPredicateFilter(allow), prompt);
        return uiDocument.Document.GetElement(reference);
    }

    /// <summary>
    /// Selects <paramref name="ids"/> and zooms the active view to them, the "show me" step of
    /// every report tool. Ids that no longer exist are dropped.
    /// </summary>
    /// <returns>
    /// How many elements were selected. Zooming is best effort: when no open view can show the
    /// elements (for example items owned by a closed view) they are still selected.
    /// </returns>
    public static int SelectAndShow(this UIDocument uiDocument, IEnumerable<long> ids)
    {
        ArgumentNullException.ThrowIfNull(uiDocument);
        ArgumentNullException.ThrowIfNull(ids);
        var document = uiDocument.Document;
        var existing = ids.Distinct()
            .Select(id => new ElementId(id))
            .Where(id => document.GetElement(id) is not null)
            .ToList();
        uiDocument.Selection.SetElementIds(existing);
        if (existing.Count > 0)
        {
            try
            {
                uiDocument.ShowElements(existing);
            }
            catch (Autodesk.Revit.Exceptions.InvalidOperationException)
            {
                // No suitable view to show them in; the selection still stands.
            }
            catch (Autodesk.Revit.Exceptions.ArgumentException)
            {
                // Elements Revit cannot zoom to (view-owned in another view); selection stands.
            }
        }

        return existing.Count;
    }

    /// <summary>Replaces the selection with <paramref name="ids"/> so the user sees what a tool touched.</summary>
    public static void Select(this UIDocument uiDocument, IEnumerable<ElementId> ids)
    {
        ArgumentNullException.ThrowIfNull(uiDocument);
        uiDocument.Selection.SetElementIds(ids.ToList());
    }
}
