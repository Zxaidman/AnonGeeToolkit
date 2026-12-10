namespace AnonGee.Core.Bulk;

/// <summary>
/// What the rule-based Bulk tools know about one element: enough to match rules without Revit.
/// </summary>
/// <param name="Id">The element id.</param>
/// <param name="Name">Its name (for a view, the view name).</param>
/// <param name="Category">Category name: "Walls", "Floor Plan" for a view.</param>
/// <param name="Level">Level name, or empty.</param>
/// <param name="Parameters">Display values by parameter name (instance first, then type).</param>
public sealed record ElementFacts(long Id, string Name, string Category, string Level, IReadOnlyDictionary<string, string> Parameters)
{
    /// <summary>Field name that matches <see cref="Name"/>.</summary>
    public const string NameField = "Name";

    /// <summary>Field name that matches <see cref="Category"/>.</summary>
    public const string CategoryField = "Category";

    /// <summary>Field name that matches <see cref="Level"/>.</summary>
    public const string LevelField = "Level";

    /// <summary>
    /// The value of <paramref name="field"/>: Name, Category, Level, else the parameter of that name.
    /// </summary>
    /// <returns>Null when the element has no such parameter.</returns>
    public string? Get(string field) => field switch
    {
        NameField => Name,
        CategoryField => Category,
        LevelField => Level,
        _ => Parameters.TryGetValue(field, out var value) ? value : null,
    };
}
