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

    /// <summary>Replaces the selection with <paramref name="ids"/> so the user sees what a tool touched.</summary>
    public static void Select(this UIDocument uiDocument, IEnumerable<ElementId> ids)
    {
        ArgumentNullException.ThrowIfNull(uiDocument);
        uiDocument.Selection.SetElementIds(ids.ToList());
    }
}
