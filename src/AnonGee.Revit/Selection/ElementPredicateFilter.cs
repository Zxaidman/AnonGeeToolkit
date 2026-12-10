using Autodesk.Revit.DB;
using Autodesk.Revit.UI.Selection;

namespace AnonGee.Revit.Selection;

/// <summary>An <see cref="ISelectionFilter"/> built from a predicate, so each tool needs no filter class of its own.</summary>
public sealed class ElementPredicateFilter : ISelectionFilter
{
    private readonly Func<Element, bool> _allow;

    /// <summary>Creates a filter that allows elements for which <paramref name="allow"/> is true.</summary>
    public ElementPredicateFilter(Func<Element, bool> allow) =>
        _allow = allow ?? throw new ArgumentNullException(nameof(allow));

    /// <inheritdoc />
    public bool AllowElement(Element elem) => elem is not null && _allow(elem);

    /// <inheritdoc />
    public bool AllowReference(Reference reference, XYZ position) => false;
}
