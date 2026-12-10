using AnonGee.Core.Diagnostics;
using AnonGee.Core.Joins;
using Autodesk.Revit.DB;

namespace AnonGee.Features.Essentials.Shared;

/// <summary>
/// Reads the geometry joins of a set of elements: the scan Unjoin by Category and Join
/// Priority both start with.
/// </summary>
/// <remarks>
/// Each joined element is fetched once, however many selected elements it is joined to.
/// Use within one API call only: the elements it hands out are not kept.
/// </remarks>
internal sealed class JoinScanner
{
    private readonly Document _document;
    private readonly Dictionary<long, Element?> _elements = [];

    /// <summary>Creates a scanner for <paramref name="document"/>.</summary>
    public JoinScanner(Document document) =>
        _document = document ?? throw new ArgumentNullException(nameof(document));

    /// <summary>
    /// Calls <paramref name="visit"/> with (selected element, element it is joined to) for every
    /// join of every element in <paramref name="selected"/>. A pair whose two elements are both
    /// selected is visited from each side.
    /// </summary>
    public void Visit(IEnumerable<Element> selected, Action<Element, Element> visit)
    {
        ArgumentNullException.ThrowIfNull(selected);
        ArgumentNullException.ThrowIfNull(visit);
        foreach (var element in selected)
        {
            ICollection<ElementId> joined;
            try
            {
                joined = JoinGeometryUtils.GetJoinedElements(_document, element);
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException ex)
            {
                // The element cannot take part in joins at all (an annotation, a link...).
                FileLog.Info($"Join scan: element {element.Id.Value} skipped: {ex.Message}");
                continue;
            }

            foreach (var id in joined)
            {
                if (Get(id.Value) is { } other)
                {
                    visit(element, other);
                }
            }
        }
    }

    /// <summary>
    /// Every distinct joined pair of <paramref name="selected"/>, in scan order, keyed once per
    /// unordered pair. The first element of each value is a selected one.
    /// </summary>
    public IReadOnlyDictionary<ElementPair, (Element A, Element B)> DistinctPairs(IEnumerable<Element> selected)
    {
        var pairs = new Dictionary<ElementPair, (Element, Element)>();
        Visit(selected, (a, b) => pairs.TryAdd(new ElementPair(a.Id.Value, b.Id.Value), (a, b)));
        return pairs;
    }

    /// <summary>The element with <paramref name="id"/>, cached; null when it no longer exists.</summary>
    public Element? Get(long id)
    {
        if (!_elements.TryGetValue(id, out var element))
        {
            element = _document.GetElement(new ElementId(id));
            _elements[id] = element;
        }

        return element;
    }
}
