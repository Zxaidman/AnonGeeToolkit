using System.Globalization;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Slabs;
using AnonGee.Features.Structural.Slabs;
using AnonGee.Features.Structural.Swap;
using Autodesk.Revit.DB;

namespace AnonGee.Features.Structural.ConvertFloor;

/// <summary>Reads floor types for <see cref="SlabTypeResolver"/> and creates missing target types.</summary>
/// <remarks>Ported from Convert Slab 1.4.1 (<c>cs_signature</c>, <c>cs_width</c>, <c>create_target_type</c>).</remarks>
internal static class SlabTypeFactory
{
    /// <summary>Type parameters carried over to a created type.</summary>
    private static readonly BuiltInParameter[] TypeParametersToCopy =
    [
        BuiltInParameter.ALL_MODEL_TYPE_COMMENTS,
        BuiltInParameter.ALL_MODEL_DESCRIPTION,
        BuiltInParameter.ALL_MODEL_TYPE_MARK,
        BuiltInParameter.KEYNOTE_PARAM,
#if REVIT2026_OR_GREATER
        BuiltInParameter.CLASSIFICATION_CODE, // Renamed from UNIFORMAT_CODE in Revit 2026.
        BuiltInParameter.CLASSIFICATION_DESCRIPTION,
#else
        BuiltInParameter.UNIFORMAT_CODE,
        BuiltInParameter.UNIFORMAT_DESCRIPTION,
#endif
        BuiltInParameter.ALL_MODEL_MANUFACTURER,
        BuiltInParameter.ALL_MODEL_MODEL,
        BuiltInParameter.ALL_MODEL_COST,
        BuiltInParameter.FIRE_RATING,
    ];

    /// <summary>The type as the resolver sees it.</summary>
    public static SlabTypeInfo Describe(FloorType type) =>
        new(type.Id.Value, SlabCategories.TypeName(type), LayerSignature(type), Width(type));

    /// <summary>
    /// A new type of <paramref name="target"/> kind named <paramref name="name"/> (made unique within
    /// that category), duplicated from a seed type and given the source's compound structure.
    /// </summary>
    /// <remarks>
    /// Uniqueness is checked against the target category only: Revit scopes type names per system
    /// family, so a Floor type and a Foundation Slab type may share a name. Checking every
    /// FloorType would rename the new type just because the source type holds that name, the
    /// opposite of 1:1 naming (the 1.4.0 fix).
    /// </remarks>
    public static FloorType Create(FloorType source, SlabKind target, string name)
    {
        var candidates = SlabCategories.TypesOf(source.Document, target);
        var seed = candidates.Count > 0 ? candidates[0] : throw new InvalidOperationException($"No {target.DisplayName()} type to duplicate.");
        var unique = SlabTypeResolver.UniqueName(name, candidates.Select(SlabCategories.TypeName));

        FloorType created;
        try
        {
            created = (FloorType)seed.Duplicate(unique);
        }
        catch (Autodesk.Revit.Exceptions.ArgumentException ex)
        {
            // Revit rejected the name anyway; fall back rather than lose the run.
            FileLog.Info($"Convert Floor: type name '{unique}' refused ({ex.Message}); using a suffix.");
            created = (FloorType)seed.Duplicate(string.Create(CultureInfo.InvariantCulture, $"{name} (converted)"));
        }

        if (source.GetCompoundStructure() is { } structure)
        {
            try
            {
                created.SetCompoundStructure(structure);
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException ex)
            {
                FileLog.Info($"Convert Floor: layers of '{SlabCategories.TypeName(source)}' not copied: {ex.Message}");
            }
        }

        foreach (var parameter in TypeParametersToCopy)
        {
            var from = source.get_Parameter(parameter);
            var to = created.get_Parameter(parameter);
            if (from is { HasValue: true } && to is { IsReadOnly: false })
            {
                ElementParameters.TryCopy(from, to, "Convert Floor");
            }
        }

        return created;
    }

    private static string? LayerSignature(FloorType type)
    {
        var structure = type.GetCompoundStructure();
        if (structure is null)
        {
            return null;
        }

        return string.Join("|", Enumerable.Range(0, structure.LayerCount).Select(i => string.Create(CultureInfo.InvariantCulture,
            $"{Math.Round(structure.GetLayerWidth(i), 9)}:{structure.GetMaterialId(i).Value}:{structure.GetLayerFunction(i)}")));
    }

    private static double Width(FloorType type) =>
        type.GetCompoundStructure()?.GetWidth()
        ?? type.get_Parameter(BuiltInParameter.FLOOR_ATTR_DEFAULT_THICKNESS_PARAM)?.AsDouble()
        ?? 0.0;
}
