using AnonGee.Core.Diagnostics;
using AnonGee.Core.Inp;
using Autodesk.Revit.DB;
using RevitException = Autodesk.Revit.Exceptions.ApplicationException;

namespace AnonGee.Features.Modeling.Shared.Builders;

/// <summary>Reads, per loaded type, the facts <see cref="ConcreteScore"/> picks a concrete type from.</summary>
/// <remarks>Ported from FramewinToBIM's <c>_material_is_concrete</c>, <c>_symbol_material</c> and <c>_has_bh</c>.</remarks>
public static class ConcreteTypes
{
    /// <summary>Every family type of <paramref name="category"/>, with its concrete facts.</summary>
    public static IReadOnlyList<TypeFacts> Sections(Document document, BuiltInCategory category)
    {
        ArgumentNullException.ThrowIfNull(document);
        return new FilteredElementCollector(document).OfCategory(category).OfClass(typeof(FamilySymbol)).Cast<FamilySymbol>()
            .Select(s => new TypeFacts(
                s.Id.Value,
                s.Family?.Name ?? string.Empty,
                s.Name,
                IsConcrete(document, Material(document, s)),
                s.LookupParameter("b") is not null && s.LookupParameter("h") is not null))
            .OrderBy(t => t.Label, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Every floor type, with its concrete facts (any layer of concrete; single horizontal structure).</summary>
    public static IReadOnlyList<TypeFacts> Floors(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var found = new List<TypeFacts>();
        foreach (var floorType in new FilteredElementCollector(document).OfClass(typeof(FloorType)).Cast<FloorType>())
        {
            var concrete = false;
            var single = false;
            if (floorType.GetCompoundStructure() is { } structure)
            {
                var layers = structure.GetLayers();
                single = !structure.IsVerticallyCompound && layers.Count >= 1;
                concrete = layers.Any(l => IsConcrete(document, document.GetElement(l.MaterialId) as Material));
            }

            found.Add(new TypeFacts(floorType.Id.Value, string.Empty, floorType.Name, concrete, single));
        }

        return found.OrderBy(t => t.Label, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// True when the material's structural asset is of class Concrete (not localised), or its
    /// class or name says concrete.
    /// </summary>
    public static bool IsConcrete(Document document, Material? material)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (material is null)
        {
            return false;
        }

        try
        {
            if (material.StructuralAssetId != ElementId.InvalidElementId
                && document.GetElement(material.StructuralAssetId) is PropertySetElement asset
                && asset.GetStructuralAsset() is { StructuralAssetClass: StructuralAssetClass.Concrete })
            {
                return true;
            }
        }
        catch (RevitException ex)
        {
            FileLog.Info($"Material '{material.Name}': structural asset not read: {ex.Message}");
        }

        return ConcreteScore.TextIsConcrete(material.MaterialClass, material.Name);
    }

    /// <summary>An element's or its type's structural material, or null.</summary>
    public static Material? Material(Document document, Element element)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(element);
        foreach (var source in new[] { element, document.GetElement(element.GetTypeId()) })
        {
            if (source?.get_Parameter(BuiltInParameter.STRUCTURAL_MATERIAL_PARAM) is { HasValue: true } parameter
                && document.GetElement(parameter.AsElementId()) is Material material)
            {
                return material;
            }
        }

        return null;
    }
}
