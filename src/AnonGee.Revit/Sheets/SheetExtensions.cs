using AnonGee.Core.Geometry2D;
using Autodesk.Revit.DB;

namespace AnonGee.Revit.Sheets;

/// <summary>Title blocks, drawing areas and view labels for sheets.</summary>
public static class SheetExtensions
{
    /// <summary>Every title block type loaded in the model.</summary>
    public static IReadOnlyList<FamilySymbol> TitleBlockTypes(this Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return new FilteredElementCollector(document)
            .OfCategory(BuiltInCategory.OST_TitleBlocks)
            .WhereElementIsElementType()
            .OfType<FamilySymbol>()
            .ToList();
    }

    /// <summary>The title block instances on <paramref name="sheet"/>, usually one.</summary>
    public static IReadOnlyList<FamilyInstance> TitleBlocks(this ViewSheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        return new FilteredElementCollector(sheet.Document, sheet.Id)
            .OfCategory(BuiltInCategory.OST_TitleBlocks)
            .WhereElementIsNotElementType()
            .OfType<FamilyInstance>()
            .ToList();
    }

    /// <summary>
    /// Gives <paramref name="sheet"/> the title block <paramref name="typeId"/>: changes the type of
    /// its first title block, or places one at the sheet origin when it has none.
    /// </summary>
    public static void SetTitleBlockType(this ViewSheet sheet, ElementId typeId)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(typeId);
        var titleBlocks = sheet.TitleBlocks();
        if (titleBlocks.Count > 0)
        {
            var existing = titleBlocks[0];
            if (existing.GetTypeId() != typeId)
            {
                existing.ChangeTypeId(typeId);
            }

            return;
        }

        var document = sheet.Document;
        var symbol = document.GetElement(typeId) as FamilySymbol
            ?? throw new InvalidOperationException("The title block type is no longer in the model.");
        if (!symbol.IsActive)
        {
            symbol.Activate();
        }

        document.Create.NewFamilyInstance(XYZ.Zero, symbol, sheet);
    }

    /// <summary>
    /// The part of the sheet views are placed in: the title block's extents, or the sheet's own
    /// outline when it has no title block. Call <c>Document.Regenerate</c> first after changing the
    /// title block.
    /// </summary>
    public static Rect2 DrawingArea(this ViewSheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        var boxes = sheet.TitleBlocks().Select(t => t.get_BoundingBox(sheet)).OfType<BoundingBoxXYZ>().ToList();
        if (boxes.Count > 0)
        {
            return new Rect2(boxes.Min(b => b.Min.X), boxes.Min(b => b.Min.Y), boxes.Max(b => b.Max.X), boxes.Max(b => b.Max.Y));
        }

        var outline = sheet.Outline;
        return new Rect2(outline.Min.U, outline.Min.V, outline.Max.U, outline.Max.V);
    }

    /// <summary>
    /// The view type as Revit's Project Browser says it ("Floor Plan", "Structural Plan", "3D View"),
    /// used to tell same-named views apart in a sheet list.
    /// </summary>
    public static string TypeLabel(this View view)
    {
        ArgumentNullException.ThrowIfNull(view);
        return view.ViewType switch
        {
            ViewType.FloorPlan => "Floor Plan",
            ViewType.CeilingPlan => "Ceiling Plan",
            ViewType.EngineeringPlan => "Structural Plan",
            ViewType.AreaPlan => "Area Plan",
            ViewType.Elevation => "Elevation",
            ViewType.Section => "Section",
            ViewType.Detail => "Detail View",
            ViewType.ThreeD => "3D View",
            ViewType.DraftingView => "Drafting View",
            ViewType.Legend => "Legend",
            ViewType.Schedule or ViewType.ColumnSchedule or ViewType.PanelSchedule => "Schedule",
            ViewType.Rendering => "Rendering",
            ViewType.Walkthrough => "Walkthrough",
            _ => view.ViewType.ToString(),
        };
    }
}
