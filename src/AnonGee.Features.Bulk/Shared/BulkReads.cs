using AnonGee.Core.Text;
using AnonGee.Revit.Bulk;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Threading;
using Autodesk.Revit.DB;

namespace AnonGee.Features.Bulk.Shared;

/// <summary>Reads every Bulk tool shares. Revit access only through the dispatcher.</summary>
public static class BulkReads
{
    /// <summary>Every element of <paramref name="kind"/> in the active model, sorted naturally by name.</summary>
    public static Task<BulkLoad<NamedItem>> LoadNamedAsync(IRevitDispatcher revit, IBulkKindRegistry kinds, string kind)
    {
        ArgumentNullException.ThrowIfNull(revit);
        ArgumentNullException.ThrowIfNull(kinds);
        var provider = kinds.Provider(kind);
        return revit.RunAsync(app =>
        {
            var document = app.RequireActiveDocument();
            var items = provider.Collect(document)
                .Where(i => !string.IsNullOrEmpty(i.Name))
                .OrderBy(i => i.Name, NaturalComparer.Instance)
                .ThenBy(i => i.Detail, NaturalComparer.Instance)
                .ToList();
            return new BulkLoad<NamedItem>(DocumentKey.Of(document), items);
        });
    }

    /// <summary>The elements of <paramref name="ids"/> that still exist, in id order given.</summary>
    public static IEnumerable<Element> Elements(Document document, IEnumerable<long> ids)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(ids);
        foreach (var id in ids)
        {
            if (document.GetElement(new ElementId(id)) is { } element)
            {
                yield return element;
            }
        }
    }
}
