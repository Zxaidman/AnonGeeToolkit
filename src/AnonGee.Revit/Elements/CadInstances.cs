using AnonGee.Core.Elements;
using Autodesk.Revit.DB;

namespace AnonGee.Revit.Elements;

/// <summary>Lists every placed CAD file (linked or imported) in a model as plain data.</summary>
/// <remarks>
/// One pass over <see cref="ImportInstance"/>; names, levels, views and worksets are looked up
/// once each and cached, so a model with thousands of imports stays fast. Raster images are
/// <c>ImageInstance</c>, not imports, and are not listed. Must run in Revit's API context.
/// Consumers: Model Health (per-instance checks) and Link Manager (groups by
/// <see cref="CadInstanceInfo.TypeId"/> for its per-file rows).
/// </remarks>
public static class CadInstances
{
    /// <summary>Every <see cref="ImportInstance"/> of <paramref name="document"/>, in id order.</summary>
    public static IReadOnlyList<CadInstanceInfo> Scan(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);

        var names = new Dictionary<ElementId, string>();
        string NameOf(ElementId id)
        {
            if (id is null || id == ElementId.InvalidElementId)
            {
                return string.Empty;
            }

            if (!names.TryGetValue(id, out var name))
            {
                name = document.GetElement(id)?.Name ?? string.Empty;
                names[id] = name;
            }

            return name;
        }

        var worksets = document.IsWorkshared ? document.GetWorksetTable() : null;
        var worksetNames = new Dictionary<WorksetId, string>();
        string WorksetOf(Element element)
        {
            if (worksets is null)
            {
                return string.Empty;
            }

            var id = element.WorksetId;
            if (!worksetNames.TryGetValue(id, out var name))
            {
                name = worksets.GetWorkset(id)?.Name ?? string.Empty;
                worksetNames[id] = name;
            }

            return name;
        }

        var result = new List<CadInstanceInfo>();
        foreach (var instance in new FilteredElementCollector(document).OfClass(typeof(ImportInstance)).Cast<ImportInstance>())
        {
            var typeId = instance.GetTypeId();
            var name = NameOf(typeId);
            if (string.IsNullOrEmpty(name))
            {
                name = instance.Category?.Name ?? "(unnamed)";
            }

            var ownerView = instance.ViewSpecific ? instance.OwnerViewId : ElementId.InvalidElementId;
            result.Add(new CadInstanceInfo(
                Id: instance.Id.Value,
                TypeId: typeId.Value,
                Name: name,
                Extension: CadInstanceInfo.ExtensionOf(name),
                IsLinked: instance.IsLinked,
                IsViewSpecific: instance.ViewSpecific,
                OwnerViewId: ownerView.Value,
                OwnerViewName: NameOf(ownerView),
                LevelName: NameOf(LevelOf(instance)),
                IsPinned: instance.Pinned,
                Workset: WorksetOf(instance)));
        }

        result.Sort((a, b) => a.Id.CompareTo(b.Id));
        return result;
    }

    /// <summary>The level an import sits on: its own level, else the "Base Level" parameter of 3D imports.</summary>
    private static ElementId LevelOf(ImportInstance instance)
    {
        if (instance.LevelId is { } level && level != ElementId.InvalidElementId)
        {
            return level;
        }

        return instance.get_Parameter(BuiltInParameter.IMPORT_BASE_LEVEL)?.AsElementId() ?? ElementId.InvalidElementId;
    }
}
