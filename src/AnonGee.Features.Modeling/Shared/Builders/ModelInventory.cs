using AnonGee.Core.Diagnostics;
using AnonGee.Core.RcAutomation;
using AnonGee.Core.Structural;
using FamilyParameter = AnonGee.Core.RcAutomation.FamilyParameter;
using FamilyParameterSet = AnonGee.Core.RcAutomation.FamilyParameterSet;
using Autodesk.Revit.DB;
using RevitException = Autodesk.Revit.Exceptions.ApplicationException;

namespace AnonGee.Features.Modeling.Shared.Builders;

/// <summary>
/// What a model contains, as plain data for <see cref="TemplateReport"/>. Read-only: no
/// transaction, safe to point at the real template.
/// </summary>
/// <remarks>
/// <para>Ported from <c>structural/inventory.py</c>. One pass per section, and each section
/// fails on its own: a model whose global parameters raise still produces a family tree.</para>
/// <para>Every parameter carries where it came from (shared, project, global, family), because
/// a workbook value written to the wrong kind vanishes on the next family reload.</para>
/// </remarks>
public static class ModelInventory
{
    /// <summary>Walks the model once per section.</summary>
    public static TemplateData Gather(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var (offset, note) = Safe(() => ModelDatum.SurveyOffsetMm(document), (null, "the survey offset could not be read"), "survey offset");
        var (categories, categoriesError) = Section(() => Categories(document), "categories");
        var (families, familiesError) = Section(() => Families(document), "families");
        return new TemplateData
        {
            Model = new TemplateModel(document.Title, document.PathName ?? string.Empty, offset, note),
            Categories = categories ?? [],
            CategoriesError = categoriesError,
            Families = families ?? [],
            FamiliesError = familiesError,
            Parameters = Safe(() => Parameters(document), new TemplateParameters([], [], [], []), "parameters"),
            Datum = Datum(document),
            Views = Safe(() => Views(document), new TemplateViews([], [], []), "views"),
        };
    }

    /// <summary>Categories with something in them: instance and type counts.</summary>
    public static IReadOnlyList<TemplateCategory> Categories(Document document)
    {
        var instances = CountByCategory(new FilteredElementCollector(document).WhereElementIsNotElementType());
        var types = CountByCategory(new FilteredElementCollector(document).WhereElementIsElementType());
        return instances.Keys.Union(types.Keys).Order(StringComparer.Ordinal)
            .Select(n => new TemplateCategory(n, types.GetValueOrDefault(n), instances.GetValueOrDefault(n)))
            .ToList();
    }

    /// <summary>Loadable and system families with their types, each type's mark and shown values.</summary>
    public static IReadOnlyList<TemplateFamily> Families(Document document)
    {
        var grouped = new Dictionary<(string Category, string Family, bool Loadable), List<TemplateType>>();
        foreach (var type in new FilteredElementCollector(document).OfClass(typeof(ElementType)).Cast<ElementType>())
        {
            var name = type.Name;
            if (string.IsNullOrEmpty(name))
            {
                continue;
            }

            var key = (type.Category?.Name ?? "(none)", FamilyName(type), type is FamilySymbol);
            if (!grouped.TryGetValue(key, out var list))
            {
                grouped[key] = list = [];
            }

            var mark = type.get_Parameter(BuiltInParameter.ALL_MODEL_TYPE_MARK)?.AsString() ?? string.Empty;
            list.Add(new TemplateType(name, mark, ShownParameters(type)));
        }

        return grouped
            .OrderBy(g => g.Key.Category, StringComparer.Ordinal)
            .ThenBy(g => g.Key.Family, StringComparer.Ordinal)
            .ThenBy(g => g.Key.Loadable)
            .Select(g => new TemplateFamily(g.Key.Category, g.Key.Family, g.Key.Loadable, g.Value.OrderBy(t => t.Name, StringComparer.Ordinal).ToList()))
            .ToList();
    }

    /// <summary>
    /// Shared and project bindings, globals, and each loaded family's parameters (read from one of
    /// its types rather than opening the family, which would take minutes).
    /// </summary>
    public static TemplateParameters Parameters(Document document)
    {
        var shared = SharedNames(document);
        var bound = Bindings(document, shared);
        return new TemplateParameters(
            bound.Where(b => b.Shared).ToList(),
            bound.Where(b => !b.Shared).ToList(),
            Safe(() => GlobalParameters(document), [], "global parameters"),
            Safe(() => FamilyParameters(document, shared), [], "family parameters"));
    }

    /// <summary>Levels by elevation and grids by name, with the numbers a workbook would match.</summary>
    public static TemplateDatum Datum(Document document)
    {
        var levels = Safe(() => ModelDatum.Levels(document).Select(l => new TemplateLevel(l.Name, l.ElevationMm)).ToList(), [], "levels");
        var grids = Safe(() => ModelDatum.Grids(document).OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new TemplateGrid(g.Key, ModelDatum.SegmentMm(g.Value))).ToList(), [], "grids");
        return new TemplateDatum(levels, grids);
    }

    /// <summary>View templates, sheets by number, and the title blocks in use ("Family : Type").</summary>
    public static TemplateViews Views(Document document)
    {
        var templates = new FilteredElementCollector(document).OfClass(typeof(View)).Cast<View>()
            .Where(v => v.IsTemplate).Select(v => v.Name).Order(StringComparer.Ordinal).ToList();
        var sheets = new FilteredElementCollector(document).OfClass(typeof(ViewSheet)).Cast<ViewSheet>()
            .Select(s => new TemplateSheet(s.SheetNumber, s.Name)).OrderBy(s => s.Number, StringComparer.Ordinal).ToList();
        var blocks = new FilteredElementCollector(document).OfCategory(BuiltInCategory.OST_TitleBlocks).OfClass(typeof(FamilyInstance))
            .Select(b => $"{FamilyName(b)} : {document.GetElement(b.GetTypeId())?.Name}")
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        return new TemplateViews(templates, sheets, blocks);
    }

    private static Dictionary<string, int> CountByCategory(FilteredElementCollector collector)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var element in collector)
        {
            if (element.Category?.Name is { } name)
            {
                counts[name] = counts.GetValueOrDefault(name) + 1;
            }
        }

        return counts;
    }

    /// <summary>
    /// Folded name → GUID of every shared parameter the model knows. Bindings hand out an
    /// InternalDefinition for shared and project parameters alike, so the definition cannot tell
    /// them apart; a bound shared parameter leaves a SharedParameterElement, which can.
    /// </summary>
    private static Dictionary<string, string> SharedNames(Document document)
    {
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var element in new FilteredElementCollector(document).OfClass(typeof(SharedParameterElement)).Cast<SharedParameterElement>())
        {
            found[ScheduleText.Fold(element.Name)] = element.GuidValue.ToString();
        }

        return found;
    }

    private static List<BoundParameter> Bindings(Document document, Dictionary<string, string> shared)
    {
        var rows = new List<BoundParameter>();
        var iterator = document.ParameterBindings.ForwardIterator();
        iterator.Reset();
        while (iterator.MoveNext())
        {
            if (iterator.Key is not { } definition)
            {
                continue;
            }

            var categories = new List<string>();
            if (iterator.Current is ElementBinding binding)
            {
                foreach (Category category in binding.Categories)
                {
                    categories.Add(category.Name);
                }
            }

            var folded = ScheduleText.Fold(definition.Name);
            rows.Add(new BoundParameter(definition.Name, Kind(definition), categories.Order(StringComparer.Ordinal).ToList(),
                iterator.Current is InstanceBinding, shared.ContainsKey(folded), shared.GetValueOrDefault(folded, string.Empty)));
        }

        return rows.OrderBy(r => r.Name.ToLowerInvariant(), StringComparer.Ordinal).ToList();
    }

    private static List<BoundParameter> GlobalParameters(Document document) =>
        GlobalParametersManager.GetAllGlobalParameters(document)
            .Select(document.GetElement)
            .OfType<GlobalParameter>()
            .Select(p => new BoundParameter(p.Name, Kind(p.GetDefinition()), [], false, false, string.Empty))
            .OrderBy(r => r.Name.ToLowerInvariant(), StringComparer.Ordinal)
            .ToList();

    private static List<FamilyParameterSet> FamilyParameters(Document document, Dictionary<string, string> shared)
    {
        var seen = new SortedDictionary<string, IReadOnlyList<FamilyParameter>>(StringComparer.Ordinal);
        foreach (var symbol in new FilteredElementCollector(document).OfClass(typeof(FamilySymbol)).Cast<FamilySymbol>())
        {
            var family = FamilyName(symbol);
            if (seen.ContainsKey(family))
            {
                continue;
            }

            seen[family] = symbol.Parameters.Cast<Parameter>()
                .Select(p => new FamilyParameter(p.Definition?.Name ?? "(unnamed)", Kind(p.Definition), shared.ContainsKey(ScheduleText.Fold(p.Definition?.Name)), p.IsReadOnly))
                .OrderBy(p => p.Name.ToLowerInvariant(), StringComparer.Ordinal)
                .ToList();
        }

        return seen.Select(p => new FamilyParameterSet(p.Key, p.Value)).ToList();
    }

    /// <summary>The dimensions and text a type carries, as shown values; empty values left out.</summary>
    private static List<KeyValuePair<string, string>> ShownParameters(Element type)
    {
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Parameter parameter in type.Parameters)
        {
            if (!parameter.HasValue)
            {
                continue;
            }

            var shown = parameter.StorageType switch
            {
                StorageType.String => parameter.AsString() ?? string.Empty,
                StorageType.Double => parameter.AsValueString() ?? string.Empty,
                StorageType.Integer => parameter.AsValueString() is { Length: > 0 } text ? text : parameter.AsInteger().ToString(System.Globalization.CultureInfo.InvariantCulture),
                _ => string.Empty,
            };
            if (shown.Length > 0)
            {
                found[parameter.Definition?.Name ?? "(unnamed)"] = shown;
            }
        }

        return found.ToList();
    }

    /// <summary>What a parameter holds, as its spec's type id ("autodesk.spec.aec:length-2.0.0"), or "".</summary>
    private static string Kind(Definition? definition)
    {
        if (definition is null)
        {
            return string.Empty;
        }

        try
        {
            return definition.GetDataType()?.TypeId ?? string.Empty;
        }
        catch (RevitException)
        {
            return string.Empty;
        }
    }

    private static string FamilyName(Element element) => element switch
    {
        FamilySymbol symbol => symbol.Family?.Name ?? "(system)",
        FamilyInstance instance => instance.Symbol?.Family?.Name ?? "(system)",
        _ => element.get_Parameter(BuiltInParameter.ALL_MODEL_FAMILY_NAME)?.AsString() is { Length: > 0 } name ? name : "(system)",
    };

    private static (T? Value, string? Error) Section<T>(Func<T> read, string what)
        where T : class
    {
        try
        {
            return (read(), null);
        }
        catch (Exception ex) when (ex is RevitException or InvalidOperationException)
        {
            FileLog.Error($"Extract Template: {what} could not be read", ex);
            return (null, ex.Message);
        }
    }

    private static T Safe<T>(Func<T> read, T fallback, string what)
    {
        try
        {
            return read();
        }
        catch (Exception ex) when (ex is RevitException or InvalidOperationException)
        {
            FileLog.Error($"Extract Template: {what} could not be read", ex);
            return fallback;
        }
    }
}
