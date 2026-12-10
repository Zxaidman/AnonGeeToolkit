using AnonGee.Core.Bulk;
using AnonGee.Core.Text;
using Autodesk.Revit.DB;

namespace AnonGee.Revit.Bulk;

/// <summary>
/// Everything the Bulk tools need to know about one kind of element in a model. One provider
/// per <see cref="BulkKindInfo.Key"/>; all of them live in <see cref="IBulkKindRegistry"/>.
/// </summary>
/// <remarks>Every member runs on Revit's thread; rename only inside a transaction.</remarks>
public interface IBulkKindProvider
{
    /// <summary>The kind and the words for it.</summary>
    BulkKindInfo Info { get; }

    /// <summary>Every element of the kind in <paramref name="document"/>, unsorted.</summary>
    IEnumerable<NamedItem> Collect(Document document);

    /// <summary>Renames one element.</summary>
    /// <returns>False when the element is gone or Revit keeps the name read-only.</returns>
    /// <exception cref="NotSupportedException">The kind cannot be renamed.</exception>
    bool Rename(Document document, long id, string newName);

    /// <summary>
    /// For kinds that views reference without being deleted with them (filters, templates):
    /// how many views use each id. Empty for every other kind.
    /// </summary>
    IReadOnlyDictionary<long, int> UsageIndex(Document document);
}
