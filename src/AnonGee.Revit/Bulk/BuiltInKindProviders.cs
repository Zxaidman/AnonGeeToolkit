using System.Text;
using AnonGee.Core.Bulk;
using AnonGee.Core.Text;
using AnonGee.Revit.Elements;
// Core.Text also has an ElementNames (name sanitising); this file wants the Revit one.
using ElementNames = AnonGee.Revit.Elements.ElementNames;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;

namespace AnonGee.Revit.Bulk;

/// <summary>
/// The providers of <see cref="BulkKinds.All"/>: how each kind is collected, renamed and
/// referenced. Ported from <c>RevitBulkTargetRepository</c> (3.0.0-alpha), which ported
/// <c>lib/anongee_bulktools</c>.
/// </summary>
public static class BuiltInKindProviders
{
    /// <summary>One provider per built-in kind, in <see cref="BulkKinds.All"/> order.</summary>
    public static IReadOnlyList<IBulkKindProvider> All { get; } = BulkKinds.All.Select(Create).ToList();

    private static IBulkKindProvider Create(BulkKindInfo info) => info.Key switch
    {
        BulkKinds.Views => new KindProvider(info, d => Views(d, templates: false)),
        BulkKinds.ViewTemplates => new KindProvider(info, d => Views(d, templates: true), usage: TemplateUsage),
        BulkKinds.Sheets => new KindProvider(info, d => Of<ViewSheet>(d).Select(s => new NamedItem(s.Id.Value, s.Name, s.SheetNumber))),
        BulkKinds.Families => new KindProvider(info, d => Of<Family>(d).Select(f => new NamedItem(f.Id.Value, f.Name, f.FamilyCategory?.Name ?? string.Empty))),
        BulkKinds.FamilyTypes => new KindProvider(info, FamilyTypes),
        BulkKinds.Levels => new KindProvider(info, d => Of<Level>(d).Select(l => new NamedItem(l.Id.Value, l.Name))),
        BulkKinds.Grids => new KindProvider(info, d => Of<Grid>(d).Select(g => new NamedItem(g.Id.Value, g.Name))),
        BulkKinds.Rooms => new KindProvider(info, Rooms, RenameRoom),
        BulkKinds.Doors => new KindProvider(info, d => Instances(d, BuiltInCategory.OST_Doors)),
        BulkKinds.Windows => new KindProvider(info, d => Instances(d, BuiltInCategory.OST_Windows)),
        BulkKinds.Walls => new KindProvider(info, d => Instances(d, BuiltInCategory.OST_Walls)),
        BulkKinds.Floors => new KindProvider(info, d => Instances(d, BuiltInCategory.OST_Floors)),
        BulkKinds.Ceilings => new KindProvider(info, d => Instances(d, BuiltInCategory.OST_Ceilings)),
        BulkKinds.Roofs => new KindProvider(info, d => Instances(d, BuiltInCategory.OST_Roofs)),
        BulkKinds.Columns => new KindProvider(info, d => Instances(d, BuiltInCategory.OST_Columns, BuiltInCategory.OST_StructuralColumns)),
        BulkKinds.StructuralFraming => new KindProvider(info, d => Instances(d, BuiltInCategory.OST_StructuralFraming)),
        BulkKinds.Foundations => new KindProvider(info, d => Instances(d, BuiltInCategory.OST_StructuralFoundation)),
        BulkKinds.Furniture => new KindProvider(info, d => Instances(d, BuiltInCategory.OST_Furniture)),
        BulkKinds.GenericModels => new KindProvider(info, d => Instances(d, BuiltInCategory.OST_GenericModel)),
        BulkKinds.Selection => new KindProvider(info, Selected),
        BulkKinds.ActiveView => new KindProvider(info, InActiveView),
        BulkKinds.ModelElements => new KindProvider(info, ModelElements),
        BulkKinds.Materials => new KindProvider(info, d => Of<Material>(d).Select(m => new NamedItem(m.Id.Value, m.Name, m.MaterialClass ?? string.Empty))),
        BulkKinds.Filters => new KindProvider(info, Filters, usage: FilterUsage),
        BulkKinds.LinePatterns => new KindProvider(info, d => Of<LinePatternElement>(d).Select(p => new NamedItem(p.Id.Value, p.Name))),
        BulkKinds.FillPatterns => new KindProvider(info, d => Of<FillPatternElement>(d).Select(p => new NamedItem(p.Id.Value, p.Name))),
        // The id is the subcategory's; it resolves to the element that carries the name, as in the pyRevit tool.
        BulkKinds.LineStyles => new KindProvider(info, LineStyles),
        BulkKinds.TextTypes => new KindProvider(info, d => Of<TextNoteType>(d).Select(t => new NamedItem(t.Id.Value, t.Name))),
        BulkKinds.DimensionTypes => new KindProvider(info, d => Of<DimensionType>(d)
            .Where(t => !string.IsNullOrEmpty(t.Name))
            .Select(t => new NamedItem(t.Id.Value, t.Name, Spaced(t.StyleType.ToString())))),
        BulkKinds.Worksets => new KindProvider(info, Worksets, RenameWorkset),
        BulkKinds.Parameters => new KindProvider(info, d => Of<ParameterElement>(d).Select(p => new NamedItem(p.Id.Value, p.Name, ParameterKind(p)))),
        _ => throw new InvalidOperationException($"No collector for built-in kind \"{info.Key}\"."),
    };

    // ── Collecting ───────────────────────────────────────────────────────────

    /// <summary>Every element of class <typeparamref name="T"/>.</summary>
    public static IEnumerable<T> Of<T>(Document document)
        where T : Element =>
        new FilteredElementCollector(document).OfClass(typeof(T)).Cast<T>();

    private static IEnumerable<NamedItem> Views(Document document, bool templates) =>
        Of<View>(document)
            .Where(v => v.IsTemplate == templates && IsBrowsable(v))
            .Select(v => new NamedItem(v.Id.Value, v.Name, Spaced(v.ViewType.ToString())));

    /// <summary>True for views a user sees in the Project Browser (not sheets, browsers or internals).</summary>
    public static bool IsBrowsable(View view)
    {
        ArgumentNullException.ThrowIfNull(view);
        return view is not ViewSheet
            && view.ViewType is not (ViewType.ProjectBrowser or ViewType.SystemBrowser or ViewType.Internal
                or ViewType.Undefined or ViewType.DrawingSheet);
    }

    private static IEnumerable<NamedItem> FamilyTypes(Document document) =>
        new FilteredElementCollector(document)
            .WhereElementIsElementType()
            .OfType<ElementType>()
            .Where(t => t.Category is { CategoryType: CategoryType.Model or CategoryType.Annotation }
                && !string.IsNullOrEmpty(t.FamilyName))
            // Detail is the uniqueness scope (NameScope.UniqueWithinDetail): type names repeat across families.
            .Select(t => new NamedItem(t.Id.Value, t.Name, $"{t.Category.Name} · {t.FamilyName}"));

    private static IEnumerable<NamedItem> Rooms(Document document) =>
        new FilteredElementCollector(document)
            .OfCategory(BuiltInCategory.OST_Rooms)
            .WhereElementIsNotElementType()
            .OfType<Room>()
            // Room.Name is "name number"; the name alone is the ROOM_NAME parameter.
            .Select(r => new NamedItem(r.Id.Value, r.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString() ?? string.Empty, r.Number ?? string.Empty));

    /// <summary>
    /// Placed elements of <paramref name="categories"/>: "Family: Type" with the mark (or the id)
    /// as detail, so identical types stay tellable apart.
    /// </summary>
    public static IEnumerable<NamedItem> Instances(Document document, params BuiltInCategory[] categories)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(categories);
        var filter = categories.Length == 1
            ? (ElementFilter)new ElementCategoryFilter(categories[0])
            : new ElementMulticategoryFilter(categories);
        return new FilteredElementCollector(document)
            .WherePasses(filter)
            .WhereElementIsNotElementType()
            .Where(e => e.Category is not null)
            .Select(e =>
            {
                var type = ElementNames.TypeOf(e);
                var mark = e.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString();
                return new NamedItem(e.Id.Value, $"{ElementNames.Family(e, type)}: {ElementNames.Type(type)}",
                    string.IsNullOrEmpty(mark) ? $"#{e.Id.Value}" : mark);
            });
    }

    /// <summary>The elements selected in Revit now (any category), when <paramref name="document"/> is the active model.</summary>
    /// <remarks><c>new UIDocument(document)</c> reads the selection of the active model's window.</remarks>
    public static IEnumerable<NamedItem> Selected(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return Mixed(new UIDocument(document).Selection.GetElementIds()
            .Select(document.GetElement)
            .Where(e => e is not null and not ElementType));
    }

    /// <summary>Every element the active view shows that has a category (annotation included).</summary>
    public static IEnumerable<NamedItem> InActiveView(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.ActiveView is not { } view)
        {
            return [];
        }

        return Mixed(new FilteredElementCollector(document, view.Id).WhereElementIsNotElementType());
    }

    /// <summary>Every placed element of a model category that takes project parameters.</summary>
    public static IEnumerable<NamedItem> ModelElements(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return Mixed(new FilteredElementCollector(document)
            .WhereElementIsNotElementType()
            .Where(e => e.Category is { CategoryType: CategoryType.Model, AllowsBoundParameters: true } && !e.ViewSpecific));
    }

    /// <summary>
    /// Elements of mixed categories: "Family: Type" (or the element name) with "Category · mark"
    /// as detail, so the list tells a door from a wall with the same type name.
    /// </summary>
    private static IEnumerable<NamedItem> Mixed(IEnumerable<Element> elements) =>
        elements
            .Where(e => e.Category is not null)
            .Select(e =>
            {
                var type = ElementNames.TypeOf(e);
                var name = type is null ? e.Name : $"{ElementNames.Family(e, type)}: {ElementNames.Type(type)}";
                var mark = e.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString();
                return new NamedItem(e.Id.Value, string.IsNullOrEmpty(name) ? $"#{e.Id.Value}" : name,
                    $"{e.Category.Name} · {(string.IsNullOrEmpty(mark) ? $"#{e.Id.Value}" : mark)}");
            });

    private static IEnumerable<NamedItem> Filters(Document document) =>
        Of<ParameterFilterElement>(document).Select(f => new NamedItem(f.Id.Value, f.Name, "Rules"))
            .Concat(Of<SelectionFilterElement>(document).Select(f => new NamedItem(f.Id.Value, f.Name, "Selection")));

    private static IEnumerable<NamedItem> LineStyles(Document document)
    {
        var lines = document.Settings.Categories.get_Item(BuiltInCategory.OST_Lines);
        if (lines is null)
        {
            yield break;
        }

        foreach (Category sub in lines.SubCategories)
        {
            yield return new NamedItem(sub.Id.Value, sub.Name);
        }
    }

    private static IEnumerable<NamedItem> Worksets(Document document) =>
        document.IsWorkshared
            ? new FilteredWorksetCollector(document)
                .OfKind(WorksetKind.UserWorkset)
                .Select(w => new NamedItem(w.Id.IntegerValue, w.Name))
            : [];

    private static string ParameterKind(ParameterElement parameter) => parameter switch
    {
        SharedParameterElement => "Shared",
        GlobalParameter => "Global",
        _ => "Project",
    };

    /// <summary>"FloorPlan" → "Floor Plan".</summary>
    public static string Spaced(string pascal)
    {
        ArgumentNullException.ThrowIfNull(pascal);
        var text = new StringBuilder(pascal.Length + 4);
        for (var i = 0; i < pascal.Length; i++)
        {
            if (i > 0 && char.IsUpper(pascal[i]) && !char.IsUpper(pascal[i - 1]))
            {
                text.Append(' ');
            }

            text.Append(pascal[i]);
        }

        return text.ToString();
    }

    // ── Renaming ─────────────────────────────────────────────────────────────

    private static bool RenameRoom(Document document, long id, string newName) =>
        document.GetElement(new ElementId(id)) is Room room
        && room.get_Parameter(BuiltInParameter.ROOM_NAME) is { IsReadOnly: false } name
        && name.Set(newName);

    private static bool RenameWorkset(Document document, long id, string newName)
    {
        WorksetTable.RenameWorkset(document, new WorksetId(checked((int)id)), newName);
        return true;
    }

    // ── Where used ───────────────────────────────────────────────────────────

    private static Dictionary<long, int> FilterUsage(Document document) =>
        CountPerView(document, view => view.AreGraphicsOverridesAllowed() ? view.GetFilters() : []);

    private static Dictionary<long, int> TemplateUsage(Document document) =>
        CountPerView(document, view => [view.ViewTemplateId]);

    /// <summary>How many views reference each id <paramref name="used"/> returns. Built once per call, not per item.</summary>
    private static Dictionary<long, int> CountPerView(Document document, Func<View, IEnumerable<ElementId>> used)
    {
        var index = new Dictionary<long, int>();
        foreach (var view in Of<View>(document))
        {
            IEnumerable<ElementId> ids;
            try
            {
                ids = used(view);
            }
            catch (Autodesk.Revit.Exceptions.InvalidOperationException)
            {
                continue; // Views that cannot hold filters.
            }

            foreach (var id in ids.Where(i => i != ElementId.InvalidElementId))
            {
                index[id.Value] = index.GetValueOrDefault(id.Value) + 1;
            }
        }

        return index;
    }
}
