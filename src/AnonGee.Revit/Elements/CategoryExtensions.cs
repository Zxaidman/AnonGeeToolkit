using Autodesk.Revit.DB;

namespace AnonGee.Revit.Elements;

/// <summary>Category tests and names that several tools need.</summary>
public static class CategoryExtensions
{
    /// <summary>Name shown for elements that have no category.</summary>
    public const string NoCategory = "(No category)";

    /// <summary>The element's built-in category, or <c>BuiltInCategory.INVALID</c>.</summary>
    public static BuiltInCategory BuiltInCategoryOf(this Element element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element.Category?.BuiltInCategory ?? BuiltInCategory.INVALID;
    }

    /// <summary>True when the element's category is one of <paramref name="categories"/>.</summary>
    public static bool IsCategory(this Element element, params BuiltInCategory[] categories)
    {
        ArgumentNullException.ThrowIfNull(categories);
        var category = element.BuiltInCategoryOf();
        return category != BuiltInCategory.INVALID && Array.IndexOf(categories, category) >= 0;
    }

    /// <summary>The category's display name, or <see cref="NoCategory"/>.</summary>
    public static string CategoryName(this Element element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element.Category?.Name ?? NoCategory;
    }

    /// <summary>Column categories: architectural and structural.</summary>
    public static readonly BuiltInCategory[] Columns = [BuiltInCategory.OST_Columns, BuiltInCategory.OST_StructuralColumns];

    /// <summary>Structural members that frame a floor: beams/framing and structural columns.</summary>
    public static readonly BuiltInCategory[] StructuralFrame = [BuiltInCategory.OST_StructuralFraming, BuiltInCategory.OST_StructuralColumns];
}
