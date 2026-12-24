using System.Globalization;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Text;
using Autodesk.Revit.DB;

namespace AnonGee.Features.Structural.ConvertColumn;

/// <summary>
/// The 3D view a guided group swap leaves behind: only the one group instance and the new
/// elements, cropped by a section box, old members red and see-through, new ones solid green.
/// </summary>
/// <remarks>
/// Old and new elements sit in exactly the same place, so solid colours alone would hide one
/// under the other. The old members get 70 % transparency and red lines; the new ones a solid
/// green surface, which shows through them. The isolation is made permanent (not the temporary
/// Hide/Isolate), so it survives closing the model and stays while the user is in Edit Group.
/// </remarks>
internal static class GroupGuideView
{
    private static readonly Color Old = new(220, 40, 40);
    private static readonly Color New = new(30, 170, 70);

    /// <summary>Margin of the section box around the group and the new elements, ft (500 mm).</summary>
    private const double Margin = 500 / 304.8;

    /// <summary>Makes the view. Runs inside the caller's transaction; returns null (and logs) when Revit refuses.</summary>
    public static View3D? Create(Document document, Group group, IReadOnlyCollection<ElementId> oldIds, IReadOnlyCollection<ElementId> newIds)
    {
        var family = new FilteredElementCollector(document).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>()
            .FirstOrDefault(t => t.ViewFamily == ViewFamily.ThreeDimensional);
        if (family is null)
        {
            return null;
        }

        try
        {
            var view = View3D.CreateIsometric(document, family.Id);
            var taken = new FilteredElementCollector(document).OfClass(typeof(View)).Cast<View>().Select(v => v.Name);
            var name = ElementNames.Sanitise(string.Create(CultureInfo.InvariantCulture,
                $"AnonGee swap - {group.GroupType?.Name ?? "group"} - {DateTime.Now:yyyy-MM-dd HHmm}"));
            view.Name = ElementNames.Unique(name, taken);
            if (view.ViewTemplateId != ElementId.InvalidElementId)
            {
                view.ViewTemplateId = ElementId.InvalidElementId;
            }

            view.DetailLevel = ViewDetailLevel.Fine;
            view.DisplayStyle = DisplayStyle.ShadingWithEdges;
            if (Box(document, newIds.Append(group.Id)) is { } box)
            {
                view.SetSectionBox(box);
                view.IsSectionBoxActive = true;
            }

            view.IsolateElementsTemporary(newIds.Append(group.Id).ToList());
            view.ConvertTemporaryHideIsolateToPermanent();

            var solid = SolidFill(document);
            foreach (var id in oldIds)
            {
                view.SetElementOverrides(id, Paint(Old, solid, transparency: 70));
            }

            foreach (var id in newIds)
            {
                view.SetElementOverrides(id, Paint(New, solid, transparency: 0));
            }

            return view;
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            FileLog.Info($"{ColumnWallConverter.ToolTitle}: guide view not made: {ex.Message}");
            return null;
        }
    }

    private static OverrideGraphicSettings Paint(Color colour, ElementId? solid, int transparency)
    {
        var settings = new OverrideGraphicSettings()
            .SetProjectionLineColor(colour)
            .SetCutLineColor(colour)
            .SetSurfaceTransparency(transparency);
        if (solid is not null)
        {
            settings.SetSurfaceForegroundPatternId(solid)
                .SetSurfaceForegroundPatternColor(colour)
                .SetCutForegroundPatternId(solid)
                .SetCutForegroundPatternColor(colour);
        }

        return settings;
    }

    private static ElementId? SolidFill(Document document) =>
        new FilteredElementCollector(document).OfClass(typeof(FillPatternElement)).Cast<FillPatternElement>()
            .FirstOrDefault(p => p.GetFillPattern().IsSolidFill)?.Id;

    private static BoundingBoxXYZ? Box(Document document, IEnumerable<ElementId> ids)
    {
        double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
        double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
        var any = false;
        foreach (var id in ids)
        {
            if (document.GetElement(id)?.get_BoundingBox(null) is not { } b)
            {
                continue;
            }

            any = true;
            minX = Math.Min(minX, b.Min.X);
            minY = Math.Min(minY, b.Min.Y);
            minZ = Math.Min(minZ, b.Min.Z);
            maxX = Math.Max(maxX, b.Max.X);
            maxY = Math.Max(maxY, b.Max.Y);
            maxZ = Math.Max(maxZ, b.Max.Z);
        }

        return any
            ? new BoundingBoxXYZ { Min = new XYZ(minX - Margin, minY - Margin, minZ - Margin), Max = new XYZ(maxX + Margin, maxY + Margin, maxZ + Margin) }
            : null;
    }
}
