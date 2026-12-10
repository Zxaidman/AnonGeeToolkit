using System.Globalization;
using AnonGee.Core.Filters;
using Autodesk.Revit.DB;
using FilterRule = AnonGee.Core.Filters.FilterRule;

namespace AnonGee.Features.Filters.FilterViewManager;

/// <summary>A view a rule can be isolated in, as the view picker lists it.</summary>
/// <param name="Id">View id.</param>
/// <param name="Label">"Name [ViewType]".</param>
/// <param name="Usable">Whether it can take a temporary isolate.</param>
/// <param name="Why">Why not, when it cannot.</param>
public sealed record ViewEntry(long Id, string Label, bool Usable, string Why);

/// <summary>A parameter offered for a condition, and whether Revit will filter on it.</summary>
/// <param name="Name">Parameter name.</param>
/// <param name="Filterable">Revit offers it for a view filter on the chosen categories.</param>
public sealed record OfferedParameter(string Name, bool Filterable);

/// <summary>
/// Reads the model for Filter View Manager: what the rule editor offers, and which elements a
/// rule matches. Everything is matched by NAME (rules travel between projects; ids do not).
/// Revit thread only.
/// </summary>
public static class RevitRuleQuery
{
    /// <summary>How many elements, and how many types, the parameter list samples.</summary>
    public const int ParameterSample = 50;

    /// <summary>
    /// Above this many elements in the rule's categories the whole-model count is skipped: it
    /// reads a parameter per element, and the answer is a footnote.
    /// </summary>
    public const int AuditCeiling = 10000;

    /// <summary>Model categories that are built-in (a rule names them, so they must mean the same thing everywhere), by name.</summary>
    public static IReadOnlyList<string> Categories(Document doc)
    {
        ArgumentNullException.ThrowIfNull(doc);
        var found = new List<string>();
        foreach (Category category in doc.Settings.Categories)
        {
            if (category.CategoryType == CategoryType.Model && category.BuiltInCategory != BuiltInCategory.INVALID)
            {
                found.Add(category.Name);
            }
        }

        return found.OrderBy(FilterNames.Key, StringComparer.Ordinal).ToList();
    }

    /// <summary>The ids of the named categories (matched Revit's way: case and spacing ignored).</summary>
    public static List<ElementId> CategoryIds(Document doc, IEnumerable<string> names)
    {
        ArgumentNullException.ThrowIfNull(doc);
        var wanted = names.Where(n => !string.IsNullOrEmpty(n)).Select(FilterNames.Key).ToHashSet(StringComparer.Ordinal);
        var ids = new List<ElementId>();
        foreach (Category category in doc.Settings.Categories)
        {
            if (wanted.Contains(FilterNames.Key(category.Name)))
            {
                ids.Add(category.Id);
            }
        }

        return ids;
    }

    /// <summary>The family names of the categories' types, deduplicated and sorted. System families (Basic Wall) included.</summary>
    public static IReadOnlyList<string> Families(Document doc, IReadOnlyCollection<string> categories) =>
        FilterNames.Dedupe(TypesOf(doc, categories).Select(t => (string?)t.FamilyName));

    /// <summary>The type names of the categories, within <paramref name="family"/> when one is given.</summary>
    public static IReadOnlyList<string> Types(Document doc, IReadOnlyCollection<string> categories, string? family) =>
        FilterNames.Dedupe(TypesOf(doc, categories)
            .Where(t => string.IsNullOrEmpty(family) || FilterNames.Same(family, t.FamilyName))
            .Select(t => (string?)t.Name));

    /// <summary>
    /// Every parameter the categories carry, each marked with whether Revit will filter on it.
    /// The filterable ones come from Revit's own list; the rest from a sample of elements and
    /// types, because a rule that isolates can use parameters a view filter cannot.
    /// </summary>
    public static IReadOnlyList<OfferedParameter> Parameters(Document doc, IReadOnlyCollection<string> categories)
    {
        ArgumentNullException.ThrowIfNull(doc);
        var ids = CategoryIds(doc, categories);
        var filterable = FilterableIds(doc, ids);
        var rows = new List<(string? Name, bool Filterable)>();
        rows.AddRange(filterable.Select(id => (NameOfParameter(doc, new ElementId(id)), true)));
        foreach (var element in Collector(doc, null, ids)?.Take(ParameterSample) ?? [])
        {
            rows.AddRange(Named(doc, element, filterable));
        }

        foreach (var type in TypesOf(doc, categories).Take(ParameterSample))
        {
            rows.AddRange(Named(doc, type, filterable));
        }

        return FilterNames.Dedupe(rows).Select(r => new OfferedParameter(r.Name, r.Payload)).ToList();
    }

    /// <summary>The names of the parameters Revit will filter on for <paramref name="categoryIds"/>.</summary>
    public static IReadOnlyList<string> FilterableNames(Document doc, ICollection<ElementId> categoryIds) =>
        FilterableIds(doc, categoryIds).Select(id => NameOfParameter(doc, new ElementId(id))).OfType<string>().ToList();

    /// <summary>A filterable parameter's display name: the parameter element's name, or the built-in label.</summary>
    public static string? NameOfParameter(Document doc, ElementId id)
    {
        ArgumentNullException.ThrowIfNull(doc);
        ArgumentNullException.ThrowIfNull(id);
        if (id.Value < 0)
        {
            try
            {
                return LabelUtils.GetLabelFor((BuiltInParameter)id.Value);
            }
            catch (Autodesk.Revit.Exceptions.ArgumentException)
            {
                return null;
            }
        }

        return doc.GetElement(id)?.Name;
    }

    /// <summary>Every view (templates left out), the active one first, then by name.</summary>
    public static IReadOnlyList<ViewEntry> Views(Document doc, long? active)
    {
        ArgumentNullException.ThrowIfNull(doc);
        using var collector = new FilteredElementCollector(doc).OfClass(typeof(View));
        return collector.Cast<View>()
            .Where(v => !v.IsTemplate)
            .Select(v =>
            {
                var (usable, why) = RevitIsolation.CanIsolate(v);
                return new ViewEntry(v.Id.Value, RevitIsolation.ViewLabel(v), usable, why);
            })
            .OrderBy(v => v.Id != active)
            .ThenBy(v => FilterNames.Key(v.Label), StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// A parameter's value as a rule compares it: a number in internal units, a Yes/No as a
    /// bool, text, or a referenced element's name. Null when the element lacks the parameter.
    /// </summary>
    public static object? ReadValue(Document doc, Element element, string name)
    {
        ArgumentNullException.ThrowIfNull(element);
        var parameter = element.LookupParameter(name);
        if (parameter is null)
        {
            var typeId = element.GetTypeId();
            parameter = typeId == ElementId.InvalidElementId ? null : doc.GetElement(typeId)?.LookupParameter(name);
        }

        if (parameter is null)
        {
            return null;
        }

        switch (parameter.StorageType)
        {
            case StorageType.Double:
                return parameter.AsDouble();
            case StorageType.Integer:
                var shown = parameter.AsValueString();
                return shown is "Yes" or "No" ? shown == "Yes" : (long)parameter.AsInteger();
            case StorageType.String:
                return parameter.AsString();
            case StorageType.ElementId:
                return doc.GetElement(parameter.AsElementId())?.Name ?? parameter.AsValueString();
            default:
                return null;
        }
    }

    /// <summary>
    /// What the rule's categories hold in <paramref name="view"/> (or the whole model), with the
    /// family, type and condition values each element needs to be judged. Types are read once.
    /// </summary>
    /// <remarks>
    /// Whole model leaves out elements owned by a view other than <paramref name="view"/>: a
    /// detail line in another sheet's view can never show here, and counting it would report a
    /// gap that does not exist.
    /// </remarks>
    public static IReadOnlyList<ElementRow> ElementRows(Document doc, View? view, FilterRule rule, bool wholeModel = false)
    {
        ArgumentNullException.ThrowIfNull(doc);
        ArgumentNullException.ThrowIfNull(rule);
        var ids = CategoryIds(doc, rule.Categories);
        var collector = Collector(doc, wholeModel ? null : view, ids);
        if (collector is null)
        {
            return [];
        }

        using (collector)
        {
            var wanted = rule.ConditionParameters();
            var types = new Dictionary<long, (string? Family, string? Type)>();
            var rows = new List<ElementRow>();
            foreach (var element in collector)
            {
                if (wholeModel && OwnedElsewhere(element, view))
                {
                    continue;
                }

                var typeId = element.GetTypeId();
                if (!types.TryGetValue(typeId.Value, out var names))
                {
                    var type = typeId == ElementId.InvalidElementId ? null : doc.GetElement(typeId) as ElementType;
                    names = (type?.FamilyName, type?.Name);
                    types[typeId.Value] = names;
                }

                var values = new Dictionary<string, object?>(StringComparer.Ordinal);
                foreach (var name in wanted)
                {
                    values[name] = ReadValue(doc, element, name);
                }

                rows.Add(new ElementRow(element.Id.Value, names.Family, names.Type, values));
            }

            return rows;
        }
    }

    /// <summary>The ids the rule matches in <paramref name="view"/>.</summary>
    public static IReadOnlyList<long> MatchingIds(Document doc, View? view, FilterRule rule) =>
        ElementRow.Select(ElementRows(doc, view, rule), rule);

    /// <summary>How many elements the rule matches in the whole model; null above <see cref="AuditCeiling"/>.</summary>
    public static int? ModelCount(Document doc, View? view, FilterRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        var ids = CategoryIds(doc, rule.Categories);
        using var collector = Collector(doc, null, ids);
        if (collector is null || collector.GetElementCount() > AuditCeiling)
        {
            return null;
        }

        return ElementRow.Select(ElementRows(doc, view, rule, wholeModel: true), rule).Count;
    }

    /// <summary>
    /// What the rule names that this project does not have, as sentences; empty when it
    /// resolves. A rule is never rewritten to fit: it may be right for another project.
    /// </summary>
    public static IReadOnlyList<string> Resolve(Document doc, FilterRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        var have = Categories(doc).Select(FilterNames.Key).ToHashSet(StringComparer.Ordinal);
        var missing = rule.Categories
            .Where(c => !have.Contains(FilterNames.Key(c)))
            .Select(c => $"this project has no category '{c}'")
            .ToList();
        if (missing.Count > 0)
        {
            return missing;
        }

        var categories = string.Join(" + ", rule.Categories);
        if (!string.IsNullOrEmpty(rule.Family) && !Families(doc, rule.Categories.ToList()).Any(f => FilterNames.Same(rule.Family, f)))
        {
            missing.Add($"no family '{rule.Family}' in {categories}");
        }

        if (!string.IsNullOrEmpty(rule.TypeName) && !Types(doc, rule.Categories.ToList(), rule.Family).Any(t => FilterNames.Same(rule.TypeName, t)))
        {
            missing.Add($"no type '{rule.TypeName}' in {(string.IsNullOrEmpty(rule.Family) ? categories : rule.Family)}");
        }

        return missing;
    }

    private static HashSet<long> FilterableIds(Document doc, ICollection<ElementId> categoryIds)
    {
        if (categoryIds.Count == 0)
        {
            return [];
        }

        try
        {
            return ParameterFilterUtilities.GetFilterableParametersInCommon(doc, categoryIds).Select(id => id.Value).ToHashSet();
        }
        catch (Autodesk.Revit.Exceptions.ArgumentException)
        {
            return []; // A category Revit will not filter at all: nothing filterable, still isolatable.
        }
    }

    private static IEnumerable<(string? Name, bool Filterable)> Named(Document doc, Element element, HashSet<long> filterable)
    {
        foreach (var parameter in ParametersOf(doc, element))
        {
            if (parameter.Definition?.Name is { Length: > 0 } name)
            {
                yield return (name, filterable.Contains(parameter.Id.Value));
            }
        }
    }

    private static IEnumerable<Parameter> ParametersOf(Document doc, Element element)
    {
        foreach (Parameter parameter in element.Parameters)
        {
            yield return parameter;
        }

        var typeId = element.GetTypeId();
        if (typeId != ElementId.InvalidElementId && doc.GetElement(typeId) is { } type)
        {
            foreach (Parameter parameter in type.Parameters)
            {
                yield return parameter;
            }
        }
    }

    private static List<ElementType> TypesOf(Document doc, IReadOnlyCollection<string> categories)
    {
        var ids = CategoryIds(doc, categories);
        if (ids.Count == 0)
        {
            return [];
        }

        using var collector = new FilteredElementCollector(doc).WherePasses(new ElementMulticategoryFilter(ids)).WhereElementIsElementType();
        return collector.OfType<ElementType>().ToList();
    }

    private static FilteredElementCollector? Collector(Document doc, View? view, List<ElementId> categoryIds)
    {
        if (categoryIds.Count == 0)
        {
            return null;
        }

        var collector = view is not null ? new FilteredElementCollector(doc, view.Id) : new FilteredElementCollector(doc);
        return collector.WherePasses(new ElementMulticategoryFilter(categoryIds)).WhereElementIsNotElementType();
    }

    private static bool OwnedElsewhere(Element element, View? view)
    {
        var owner = element.OwnerViewId;
        if (owner is null || owner == ElementId.InvalidElementId)
        {
            return false;
        }

        return view is null || owner.Value != view.Id.Value;
    }

    /// <summary>An id as text, for messages.</summary>
    internal static string Text(long id) => id.ToString(CultureInfo.InvariantCulture);
}
