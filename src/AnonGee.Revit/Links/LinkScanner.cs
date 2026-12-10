using AnonGee.Core.Links;
using AnonGee.Core.Elements;
using AnonGee.Revit.Elements;
using Autodesk.Revit.DB;

namespace AnonGee.Revit.Links;

/// <summary>
/// Lists every external model and CAD file in a model as plain <see cref="LinkInfo"/> rows,
/// one per link type. Read-only; needs no transaction.
/// </summary>
/// <remarks>
/// <para>Shared helper (owner: Link Manager). Model Health and Bulk Purge read links through it.</para>
/// <para>
/// CAD instances come from <see cref="CadInstances"/> (owner: Model Health), grouped by type,
/// so the two tools never collect CAD differently. CAD types with no instance and no file
/// reference are left out: they are leftovers for Purge, not links.
/// </para>
/// </remarks>
public static class LinkScanner
{
    /// <summary>Scans <paramref name="document"/>.</summary>
    /// <param name="document">The open model.</param>
    /// <param name="activeView">The view whose hide/show state is reported, or null to skip it.</param>
    /// <returns>Revit links first, then CAD, each sorted by name.</returns>
    public static IReadOnlyList<LinkInfo> Scan(Document document, View? activeView)
    {
        ArgumentNullException.ThrowIfNull(document);
        var view = activeView is { IsTemplate: false } ? activeView : null;
        return [.. ScanRevit(document, view), .. ScanCad(document, view)];
    }

    /// <summary>The <see cref="LinkStatus"/> of a Revit link type.</summary>
    public static LinkStatus StatusOf(RevitLinkType type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return type.LocallyUnloaded ? LinkStatus.UnloadedForMe : Map(type.GetLinkedFileStatus());
    }

    /// <summary>The full path Revit shows for an external file element, or empty when it has none.</summary>
    public static string PathOf(Document document, ElementId typeId)
    {
        ArgumentNullException.ThrowIfNull(document);
        try
        {
            if (!ExternalFileUtils.IsExternalFileReference(document, typeId))
            {
                return string.Empty;
            }

            var path = ExternalFileUtils.GetExternalFileReference(document, typeId).GetAbsolutePath();
            return path is null ? string.Empty : ModelPathUtils.ConvertModelPathToUserVisiblePath(path);
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException)
        {
            return string.Empty; // Cloud or server resources without a file path.
        }
    }

    private static List<LinkInfo> ScanRevit(Document document, View? view)
    {
        var instancesByType = new FilteredElementCollector(document)
            .OfClass(typeof(RevitLinkInstance))
            .Cast<RevitLinkInstance>()
            .GroupBy(i => i.GetTypeId().Value)
            .ToDictionary(g => g.Key, g => g.Cast<Element>().ToList());

        return new FilteredElementCollector(document)
            .OfClass(typeof(RevitLinkType))
            .Cast<RevitLinkType>()
            .Select(type => Row(document, type, LinkKind.Revit, StatusOf(type), type.IsNestedLink,
                instancesByType.GetValueOrDefault(type.Id.Value) ?? [], view))
            .OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static List<LinkInfo> ScanCad(Document document, View? view)
    {
        var instancesByType = CadInstances.Scan(document)
            .GroupBy(i => i.TypeId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var rows = new List<LinkInfo>();
        foreach (var type in new FilteredElementCollector(document).OfClass(typeof(CADLinkType)).Cast<CADLinkType>())
        {
            var infos = instancesByType.GetValueOrDefault(type.Id.Value) ?? [];
            var isLinked = ExternalFileUtils.IsExternalFileReference(document, type.Id);
            if (!isLinked && infos.Count == 0)
            {
                continue;
            }

            var status = isLinked ? CadStatusOf(document, type.Id) : LinkStatus.Imported;
            var elements = infos.Select(i => document.GetElement(new ElementId(i.Id))).OfType<Element>().ToList();
            rows.Add(Row(document, type, LinkKind.Cad, status, isNested: false, elements, view));
        }

        return [.. rows.OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    private static LinkStatus CadStatusOf(Document document, ElementId typeId)
    {
        try
        {
            return Map(ExternalFileUtils.GetExternalFileReference(document, typeId).GetLinkedFileStatus());
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException)
        {
            return LinkStatus.Invalid; // One unreadable reference must not hide every other link.
        }
    }

    private static LinkInfo Row(Document document, ElementType type, LinkKind kind, LinkStatus status, bool isNested,
        IReadOnlyCollection<Element> instances, View? view)
    {
        int inView = 0, hidden = 0;
        if (view is not null)
        {
            foreach (var instance in instances.Where(i => i.CanBeHidden(view)))
            {
                inView++;
                hidden += instance.IsHidden(view) ? 1 : 0;
            }
        }

        return new LinkInfo(
            type.Id.Value,
            type.Name,
            kind,
            status,
            PathOf(document, type.Id),
            isNested,
            instances.Select(i => i.Id.Value).ToList(),
            instances.Count(i => i.Pinned),
            inView,
            hidden);
    }

    private static LinkStatus Map(LinkedFileStatus status) => status switch
    {
        LinkedFileStatus.Loaded => LinkStatus.Loaded,
        LinkedFileStatus.Unloaded => LinkStatus.Unloaded,
        LinkedFileStatus.LocallyUnloaded => LinkStatus.UnloadedForMe,
        LinkedFileStatus.NotFound => LinkStatus.NotFound,
        LinkedFileStatus.InClosedWorkset => LinkStatus.ClosedWorkset,
        LinkedFileStatus.CanBeUpgraded => LinkStatus.NeedsUpgrade,
        LinkedFileStatus.Imported => LinkStatus.Imported,
        _ => LinkStatus.Invalid, // Invalid, and any value a later Revit adds.
    };
}
