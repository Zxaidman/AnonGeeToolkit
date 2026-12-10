using AnonGee.Core.Diagnostics;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.DB.Mechanical;

namespace AnonGee.Revit.Annotation;

/// <summary>Reading, placing and moving tags in one view, for every tag kind Revit has.</summary>
public static class ViewTags
{
    /// <summary>Every tag in <paramref name="view"/>: independent tags and room, space and area tags.</summary>
    public static IReadOnlyList<Element> InView(Document document, View view)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(view);
        var independent = new FilteredElementCollector(document, view.Id).OfClass(typeof(IndependentTag)).ToElements();
        var spatial = new FilteredElementCollector(document, view.Id).OfClass(typeof(SpatialElementTag)).ToElements();
        return [.. independent, .. spatial];
    }

    /// <summary>True when <paramref name="element"/> is a tag this class can move.</summary>
    public static bool IsTag(Element element) => element is IndependentTag or SpatialElementTag;

    /// <summary>Ids of the host-model elements that already carry a tag in <paramref name="view"/>.</summary>
    public static HashSet<long> TaggedElementIds(Document document, View view)
    {
        var result = new HashSet<long>();
        foreach (var tag in InView(document, view))
        {
            switch (tag)
            {
                case IndependentTag independent:
                    foreach (var id in independent.GetTaggedLocalElementIds())
                    {
                        result.Add(id.Value);
                    }

                    break;
                case RoomTag room when room.TaggedLocalRoomId is { } roomId && roomId != ElementId.InvalidElementId:
                    result.Add(roomId.Value);
                    break;
                case SpaceTag { Space: { } space }:
                    result.Add(space.Id.Value);
                    break;
                case AreaTag { Area: { } area }:
                    result.Add(area.Id.Value);
                    break;
            }
        }

        return result;
    }

    /// <summary>The tag head position, or null for an element that is not a tag.</summary>
    public static XYZ? HeadOf(Element tag) => tag switch
    {
        IndependentTag independent => independent.TagHeadPosition,
        SpatialElementTag spatial => spatial.TagHeadPosition,
        _ => null,
    };

    /// <summary>Moves a tag's head by <paramref name="delta"/> (model vector). Leaders stay attached.</summary>
    /// <returns>False when the element is not a tag or Revit refused the move.</returns>
    public static bool MoveHead(Element tag, XYZ delta)
    {
        ArgumentNullException.ThrowIfNull(delta);
        try
        {
            switch (tag)
            {
                case IndependentTag independent:
                    independent.TagHeadPosition = independent.TagHeadPosition.Add(delta);
                    return true;
                case SpatialElementTag spatial:
                    spatial.TagHeadPosition = spatial.TagHeadPosition.Add(delta);
                    return true;
                default:
                    return false;
            }
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            FileLog.Info($"Tag {tag.Id.Value} could not move: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Places one tag on <paramref name="element"/> in <paramref name="view"/>. Call inside a
    /// transaction. Room, space and area tags go at <paramref name="head"/> too.
    /// </summary>
    /// <param name="document">The model.</param>
    /// <param name="view">A plan, section or elevation.</param>
    /// <param name="element">The element to tag.</param>
    /// <param name="kind">How the element's category is tagged (see <see cref="TagCategories"/>).</param>
    /// <param name="tagTypeId">The tag type to use.</param>
    /// <param name="head">Where the tag head goes.</param>
    /// <param name="leader">Draw a leader.</param>
    /// <param name="orientation">Independent tags only.</param>
    /// <returns>The new tag, or null when Revit refused (the reason is logged).</returns>
    public static Element? Place(
        Document document, View view, Element element, TagKind kind, ElementId tagTypeId, XYZ head, bool leader, TagOrientation orientation)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(head);
        try
        {
            var point = new UV(head.X, head.Y);
            SpatialElementTag? spatial = kind switch
            {
                TagKind.Room when element is Room => document.Create.NewRoomTag(new LinkElementId(element.Id), point, view.Id),
                TagKind.Space when element is Space space => document.Create.NewSpaceTag(space, point, view),
                TagKind.Area when element is Area area && view is ViewPlan plan => document.Create.NewAreaTag(plan, area, point),
                _ => null,
            };

            if (kind != TagKind.Independent)
            {
                if (spatial is null)
                {
                    return null;
                }

                if (spatial.GetTypeId() != tagTypeId)
                {
                    spatial.ChangeTypeId(tagTypeId);
                }

                spatial.HasLeader = leader;
                return spatial;
            }

            return IndependentTag.Create(document, tagTypeId, view.Id, new Reference(element), leader, orientation, head);
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            FileLog.Info($"Element {element.Id.Value} could not be tagged: {ex.Message}");
            return null;
        }
    }

    /// <summary>The tag types loaded for <paramref name="tagCategory"/>, as "Family : Type", default first.</summary>
    public static IReadOnlyList<(ElementId Id, string Name)> TypesOf(Document document, BuiltInCategory tagCategory)
    {
        ArgumentNullException.ThrowIfNull(document);
        var types = new FilteredElementCollector(document)
            .OfCategory(tagCategory)
            .WhereElementIsElementType()
            .OfType<FamilySymbol>()
            .Select(s => (s.Id, Name: $"{s.FamilyName} : {s.Name}"))
            .OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        var defaultId = document.GetDefaultFamilyTypeId(new ElementId(tagCategory));
        var index = types.FindIndex(t => t.Id == defaultId);
        if (index > 0)
        {
            var first = types[index];
            types.RemoveAt(index);
            types.Insert(0, first);
        }

        return types;
    }
}
