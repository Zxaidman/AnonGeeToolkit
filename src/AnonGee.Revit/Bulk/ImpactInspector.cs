using System.Globalization;
using AnonGee.Core.Bulk;
using AnonGee.Core.Text;
using Autodesk.Revit.DB;

namespace AnonGee.Revit.Bulk;

/// <summary>Works out what deleting an element would take with it. Changes nothing; Revit thread only.</summary>
public static class ImpactInspector
{
    /// <summary>
    /// Counts what Revit would delete with element <paramref name="id"/>, by category, plus the
    /// views that use it per <paramref name="usedBy"/> (from <see cref="IBulkKindProvider.UsageIndex"/>).
    /// </summary>
    public static ItemImpact Inspect(Document document, long id, IReadOnlyDictionary<long, int> usedBy)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(usedBy);
        var element = document.GetElement(new ElementId(id));
        if (element is null)
        {
            return ItemImpact.None;
        }

        // Count only what a user would recognise: model and annotation elements, and views.
        // Sketches and other internals are left out.
        var byCategory = new Dictionary<string, int>(StringComparer.CurrentCulture);
        var dependents = 0;
        foreach (var dependentId in element.GetDependentElements(null))
        {
            if (dependentId.Value == id || document.GetElement(dependentId) is not { } dependent)
            {
                continue;
            }

            string? label = dependent switch
            {
                View { IsTemplate: false } => "Views",
                _ when dependent.Category is { CategoryType: CategoryType.Model or CategoryType.Annotation } category => category.Name,
                _ => null,
            };
            if (label is not null)
            {
                dependents++;
                byCategory[label] = byCategory.GetValueOrDefault(label) + 1;
            }
        }

        var views = usedBy.GetValueOrDefault(id);
        if (dependents == 0 && views == 0)
        {
            return ItemImpact.None;
        }

        var parts = byCategory
            .OrderByDescending(p => p.Value)
            .Take(3)
            .Select(p => string.Create(CultureInfo.CurrentCulture, $"{p.Value} {p.Key}"))
            .ToList();
        if (byCategory.Count > 3)
        {
            parts.Add($"+{byCategory.Count - 3} more");
        }

        if (views > 0)
        {
            parts.Add($"used in {Plural.Of(views, "view")}");
        }

        return new ItemImpact(dependents, views, string.Join(", ", parts));
    }
}
