using Autodesk.Revit.DB;

namespace AnonGee.Revit.Elements;

/// <summary>Short, typed element queries. Every one returns a materialised list, safe to enumerate twice.</summary>
public static class CollectorExtensions
{
    /// <summary>All non-type elements of class <typeparamref name="T"/> in the document.</summary>
    public static IReadOnlyList<T> InstancesOf<T>(this Document document)
        where T : Element
    {
        ArgumentNullException.ThrowIfNull(document);
        return new FilteredElementCollector(document).OfClass(typeof(T)).WhereElementIsNotElementType().Cast<T>().ToList();
    }

    /// <summary>All elements of class <typeparamref name="T"/> (types or not, whatever the class is).</summary>
    public static IReadOnlyList<T> AllOf<T>(this Document document)
        where T : Element
    {
        ArgumentNullException.ThrowIfNull(document);
        return new FilteredElementCollector(document).OfClass(typeof(T)).Cast<T>().ToList();
    }

    /// <summary>All instances of <paramref name="category"/>, optionally only those visible in <paramref name="view"/>.</summary>
    public static IReadOnlyList<Element> InstancesOf(this Document document, BuiltInCategory category, View? view = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        var collector = view is null ? new FilteredElementCollector(document) : new FilteredElementCollector(document, view.Id);
        return collector.OfCategory(category).WhereElementIsNotElementType().ToElements().ToList();
    }

    /// <summary>All element types of <paramref name="category"/>, for example every floor type.</summary>
    public static IReadOnlyList<T> TypesOf<T>(this Document document, BuiltInCategory category)
        where T : ElementType
    {
        ArgumentNullException.ThrowIfNull(document);
        return new FilteredElementCollector(document).OfCategory(category).WhereElementIsElementType().OfType<T>().ToList();
    }

    /// <summary>Levels sorted by elevation.</summary>
    public static IReadOnlyList<Level> LevelsByElevation(this Document document) =>
        document.AllOf<Level>().OrderBy(l => l.Elevation).ToList();
}
