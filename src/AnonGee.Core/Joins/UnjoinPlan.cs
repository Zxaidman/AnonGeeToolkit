namespace AnonGee.Core.Joins;

/// <summary>One category the selection is joined to, and the pairs that join it.</summary>
/// <param name="Key">Category id (or <see cref="UnjoinPlan.NoCategoryKey"/>).</param>
/// <param name="Name">Category display name.</param>
/// <param name="Pairs">Every joined pair whose other element is in this category.</param>
public sealed record JoinCategory(long Key, string Name, IReadOnlySet<ElementPair> Pairs)
{
    /// <summary>The pick-list row: "Floors (3 joins)".</summary>
    public string Label => JoinLabels.CategoryRow(Name, Pairs.Count);
}

/// <summary>
/// Groups joined pairs by the category of the element a selected element is joined to
/// (Unjoin by Category).
/// </summary>
/// <remarks>
/// A pair whose two elements are both selected is found from both sides, so it can sit in
/// two categories. <see cref="PairsFor"/> unions the chosen categories, so it is still
/// unjoined once.
/// </remarks>
public sealed class UnjoinPlan
{
    /// <summary>Key used for elements without a category.</summary>
    public const long NoCategoryKey = -1;

    private readonly Dictionary<long, HashSet<ElementPair>> _pairs = [];
    private readonly Dictionary<long, string> _names = [];

    /// <summary>Records that a selected element and an element of category <paramref name="categoryKey"/> are joined.</summary>
    public void Add(long selectedId, long joinedId, long categoryKey, string categoryName)
    {
        if (!_pairs.TryGetValue(categoryKey, out var set))
        {
            set = [];
            _pairs[categoryKey] = set;
            _names[categoryKey] = string.IsNullOrEmpty(categoryName) ? JoinLabels.NoCategory : categoryName;
        }

        set.Add(new ElementPair(selectedId, joinedId));
    }

    /// <summary>True when nothing is joined.</summary>
    public bool IsEmpty => _pairs.Count == 0;

    /// <summary>The categories, sorted by name ignoring case.</summary>
    public IReadOnlyList<JoinCategory> Categories =>
        _pairs.Select(p => new JoinCategory(p.Key, _names[p.Key], p.Value))
            .OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>Every distinct pair joined to any of <paramref name="categoryKeys"/>.</summary>
    public IReadOnlySet<ElementPair> PairsFor(IEnumerable<long> categoryKeys)
    {
        ArgumentNullException.ThrowIfNull(categoryKeys);
        var result = new HashSet<ElementPair>();
        foreach (var key in categoryKeys)
        {
            if (_pairs.TryGetValue(key, out var set))
            {
                result.UnionWith(set);
            }
        }

        return result;
    }

    /// <summary>The display name of <paramref name="categoryKey"/>.</summary>
    public string NameOf(long categoryKey) => _names.TryGetValue(categoryKey, out var name) ? name : JoinLabels.NoCategory;
}
