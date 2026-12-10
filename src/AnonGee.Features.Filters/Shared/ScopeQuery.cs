using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace AnonGee.Features.Filters.Shared;

/// <summary>
/// Categories and elements within an <see cref="ElementScope"/>. Shared by One/Multi Filter
/// Parameter and Parameter Combine, which collected them the same way in Python.
/// Runs on Revit's thread only.
/// </summary>
public static class ScopeQuery
{
    /// <summary>
    /// The names of the categories present in <paramref name="scope"/>, sorted.
    /// </summary>
    /// <remarks>
    /// Whole model: model categories that take bound parameters and have at least one placed
    /// element. Active view: the categories of what the view shows (model categories only when
    /// <paramref name="modelOnly"/>). Selection: the categories of the selected elements.
    /// </remarks>
    public static IReadOnlyList<string> Categories(UIDocument uiDocument, ElementScope scope, bool modelOnly = false)
    {
        ArgumentNullException.ThrowIfNull(uiDocument);
        var doc = uiDocument.Document;
        var names = new HashSet<string>(StringComparer.Ordinal);
        switch (scope)
        {
            case ElementScope.WholeModel:
                foreach (Category category in doc.Settings.Categories)
                {
                    if (category.CategoryType != CategoryType.Model || !category.AllowsBoundParameters)
                    {
                        continue;
                    }

                    using var collector = new FilteredElementCollector(doc)
                        .WherePasses(new ElementCategoryFilter(category.Id))
                        .WhereElementIsNotElementType();
                    if (collector.GetElementCount() > 0)
                    {
                        names.Add(category.Name);
                    }
                }

                break;
            case ElementScope.ActiveView:
                if (doc.ActiveView is { } view)
                {
                    using var collector = new FilteredElementCollector(doc, view.Id).WhereElementIsNotElementType();
                    foreach (var element in collector)
                    {
                        if (element.Category is { } category && (!modelOnly || category.CategoryType == CategoryType.Model))
                        {
                            names.Add(category.Name);
                        }
                    }
                }

                break;
            case ElementScope.Selection:
                foreach (var id in uiDocument.Selection.GetElementIds())
                {
                    if (doc.GetElement(id)?.Category is { } category)
                    {
                        names.Add(category.Name);
                    }
                }

                break;
        }

        return names.Order(StringComparer.Ordinal).ToList();
    }

    /// <summary>The placed elements of the named categories in <paramref name="scope"/>, in collector order.</summary>
    public static IReadOnlyList<Element> Elements(UIDocument uiDocument, IReadOnlyCollection<string> categoryNames, ElementScope scope)
    {
        ArgumentNullException.ThrowIfNull(uiDocument);
        ArgumentNullException.ThrowIfNull(categoryNames);
        var doc = uiDocument.Document;
        if (categoryNames.Count == 0)
        {
            return [];
        }

        var wanted = new HashSet<string>(categoryNames, StringComparer.Ordinal);
        if (scope == ElementScope.Selection)
        {
            return uiDocument.Selection.GetElementIds()
                .Select(doc.GetElement)
                .Where(e => e?.Category is { } c && wanted.Contains(c.Name))
                .ToList();
        }

        var ids = new List<ElementId>();
        foreach (Category category in doc.Settings.Categories)
        {
            if (wanted.Contains(category.Name))
            {
                ids.Add(category.Id);
            }
        }

        if (ids.Count == 0)
        {
            return [];
        }

        using var collector = scope == ElementScope.ActiveView && doc.ActiveView is { } view
            ? new FilteredElementCollector(doc, view.Id)
            : new FilteredElementCollector(doc);
        return collector.WherePasses(new ElementMulticategoryFilter(ids)).WhereElementIsNotElementType().ToElements().ToList();
    }
}
