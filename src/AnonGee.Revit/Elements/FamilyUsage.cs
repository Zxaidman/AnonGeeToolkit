using AnonGee.Core.Elements;
using Autodesk.Revit.DB;

namespace AnonGee.Revit.Elements;

/// <summary>Every family in a model with its type count and placed instances, as plain data.</summary>
/// <remarks>
/// One pass over <see cref="FamilyInstance"/>, with the type-to-family lookup cached, so the
/// cost is one collector plus one <c>GetElement</c> per type rather than per instance. Read
/// <see cref="FamilyUsageInfo"/>'s remarks before treating "no placed instances" as unused.
/// Must run in Revit's API context. Consumers: Model Health (in-place families, family
/// counts) and Bulk Purge (unused-family candidates).
/// </remarks>
public static class FamilyUsage
{
    /// <summary>Every <see cref="Family"/> of <paramref name="document"/>, by name.</summary>
    public static IReadOnlyList<FamilyUsageInfo> Scan(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);

        var familyOfType = new Dictionary<ElementId, ElementId>();
        var placed = new Dictionary<ElementId, List<long>>();
        foreach (var instance in new FilteredElementCollector(document).OfClass(typeof(FamilyInstance)).WhereElementIsNotElementType())
        {
            var typeId = instance.GetTypeId();
            if (!familyOfType.TryGetValue(typeId, out var familyId))
            {
                familyId = (document.GetElement(typeId) as FamilySymbol)?.Family?.Id ?? ElementId.InvalidElementId;
                familyOfType[typeId] = familyId;
            }

            if (familyId == ElementId.InvalidElementId)
            {
                continue;
            }

            if (!placed.TryGetValue(familyId, out var ids))
            {
                ids = [];
                placed[familyId] = ids;
            }

            ids.Add(instance.Id.Value);
        }

        var result = new List<FamilyUsageInfo>();
        foreach (var family in new FilteredElementCollector(document).OfClass(typeof(Family)).Cast<Family>())
        {
            var ids = placed.TryGetValue(family.Id, out var list) ? list : [];
            ids.Sort();
            result.Add(new FamilyUsageInfo(
                FamilyId: family.Id.Value,
                Name: family.Name,
                Category: family.FamilyCategory?.Name ?? string.Empty,
                IsInPlace: family.IsInPlace,
                TypeCount: family.GetFamilySymbolIds().Count,
                PlacedInstanceCount: ids.Count,
                InstanceIds: ids));
        }

        result.Sort((a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.Name, b.Name));
        return result;
    }
}
