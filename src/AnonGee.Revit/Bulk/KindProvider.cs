using AnonGee.Core.Bulk;
using AnonGee.Core.Text;
using Autodesk.Revit.DB;

namespace AnonGee.Revit.Bulk;

/// <summary>
/// An <see cref="IBulkKindProvider"/> made of delegates, so each built-in kind is a few lines in
/// <see cref="BuiltInKindProviders"/> rather than a class of its own.
/// </summary>
public sealed class KindProvider : IBulkKindProvider
{
    private static readonly IReadOnlyDictionary<long, int> NoUsage = new Dictionary<long, int>();

    private readonly Func<Document, IEnumerable<NamedItem>> _collect;
    private readonly Func<Document, long, string, bool>? _rename;
    private readonly Func<Document, IReadOnlyDictionary<long, int>>? _usage;

    /// <summary>Creates the provider.</summary>
    /// <param name="info">The kind.</param>
    /// <param name="collect">Lists the elements.</param>
    /// <param name="rename">Renames one; null uses <see cref="RenameElement"/> when the kind can be renamed.</param>
    /// <param name="usage">Where-used index; null for none.</param>
    public KindProvider(
        BulkKindInfo info,
        Func<Document, IEnumerable<NamedItem>> collect,
        Func<Document, long, string, bool>? rename = null,
        Func<Document, IReadOnlyDictionary<long, int>>? usage = null)
    {
        Info = info ?? throw new ArgumentNullException(nameof(info));
        _collect = collect ?? throw new ArgumentNullException(nameof(collect));
        _rename = rename ?? (info.Can(BulkCapabilities.Rename) ? RenameElement : null);
        _usage = usage;
    }

    /// <inheritdoc />
    public BulkKindInfo Info { get; }

    /// <inheritdoc />
    public IEnumerable<NamedItem> Collect(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return _collect(document);
    }

    /// <inheritdoc />
    public bool Rename(Document document, long id, string newName)
    {
        ArgumentNullException.ThrowIfNull(document);
        return _rename is null
            ? throw new NotSupportedException($"{Info.Title} cannot be renamed.")
            : _rename(document, id, newName);
    }

    /// <inheritdoc />
    public IReadOnlyDictionary<long, int> UsageIndex(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return _usage?.Invoke(document) ?? NoUsage;
    }

    /// <summary>Sets <c>Element.Name</c>; false when the element is gone.</summary>
    public static bool RenameElement(Document document, long id, string newName)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.GetElement(new ElementId(id)) is not { } element)
        {
            return false;
        }

        element.Name = newName;
        return true;
    }
}
