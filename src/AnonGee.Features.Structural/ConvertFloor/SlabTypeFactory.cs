using System.Globalization;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Slabs;
using AnonGee.Features.Structural.Slabs;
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
                SlabParameters.TryCopy(from, to);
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

/// <summary>Copies instance parameters from the source slab to its replacement.</summary>
/// <remarks>Ported from Convert Slab 1.4.1 (<c>copy_instance_params</c>, <c>find_target_param</c>).</remarks>
internal static class SlabParameters
{
    /// <summary>
    /// Parameters never copied: identity, placement already set explicitly, and computed values.
    /// Matched on the enum name so a parameter renamed or removed in a later Revit year is simply never met.
    /// </summary>
    private static readonly HashSet<string> Skipped = new(StringComparer.Ordinal)
    {
        "ELEM_FAMILY_PARAM", "ELEM_TYPE_PARAM", "ELEM_FAMILY_AND_TYPE_PARAM",
        "ELEM_CATEGORY_PARAM", "ELEM_CATEGORY_PARAM_MT", "ID_PARAM",
        "LEVEL_PARAM", "SCHEDULE_LEVEL_PARAM", "SKETCH_PLANE_PARAM",
        "FLOOR_ATTR_THICKNESS_PARAM", "FLOOR_ATTR_DEFAULT_THICKNESS_PARAM",
        "HOST_AREA_COMPUTED", "HOST_VOLUME_COMPUTED", "HOST_PERIMETER_COMPUTED",
        "DESIGN_OPTION_ID", "EDITED_BY", "ELEM_TYPE_LABEL", "ROOF_SLOPE",
        "ELEMENT_LOCKED_PARAM", "STRUCTURAL_ANALYTICAL_MODEL",
    };

    /// <summary>Copies every writable instance parameter that has a counterpart; returns the count and the names without one.</summary>
    public static (int Copied, List<string> Missed) CopyInstance(Element source, Element target)
    {
        var copied = 0;
        var missed = new List<string>();

        // Phase and workset first: they can cascade onto other values.
        foreach (var parameter in new[] { BuiltInParameter.PHASE_CREATED, BuiltInParameter.PHASE_DEMOLISHED, BuiltInParameter.ELEM_PARTITION_PARAM })
        {
            var from = source.get_Parameter(parameter);
            var to = target.get_Parameter(parameter);
            if (from is { HasValue: true } && to is { IsReadOnly: false } && TryCopy(from, to))
            {
                copied++;
            }
        }

        foreach (Parameter from in source.Parameters)
        {
            if (from.IsReadOnly || !from.HasValue)
            {
                continue;
            }

            if (from.Definition is InternalDefinition { BuiltInParameter: var builtIn }
                && builtIn != BuiltInParameter.INVALID
                && Skipped.Contains(builtIn.ToString()))
            {
                continue;
            }

            var to = FindCounterpart(target, from);
            if (to is null)
            {
                missed.Add(from.Definition.Name);
                continue;
            }

            if (to.IsReadOnly || to.StorageType != from.StorageType)
            {
                continue;
            }

            if (TryCopy(from, to))
            {
                copied++;
            }
            else
            {
                missed.Add(from.Definition.Name);
            }
        }

        return (copied, missed);
    }

    /// <summary>Copies the stored value of <paramref name="from"/> to <paramref name="to"/> (same storage type).</summary>
    public static void CopyValue(Parameter from, Parameter to)
    {
        switch (from.StorageType)
        {
            case StorageType.Double:
                to.Set(from.AsDouble());
                break;
            case StorageType.Integer:
                to.Set(from.AsInteger());
                break;
            case StorageType.String:
                to.Set(from.AsString() ?? string.Empty);
                break;
            case StorageType.ElementId:
                to.Set(from.AsElementId());
                break;
        }
    }

    /// <summary>Copies the value, logging and returning false when Revit refuses it.</summary>
    public static bool TryCopy(Parameter from, Parameter to)
    {
        try
        {
            CopyValue(from, to);
            return true;
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            FileLog.Info($"Convert Floor: parameter '{from.Definition.Name}' not copied: {ex.Message}");
            return false;
        }
    }

    /// <summary>Same built-in parameter, else same shared GUID, else same name.</summary>
    private static Parameter? FindCounterpart(Element target, Parameter from)
    {
        if (from.Definition is InternalDefinition { BuiltInParameter: var builtIn } && builtIn != BuiltInParameter.INVALID
            && target.get_Parameter(builtIn) is { } byBuiltIn)
        {
            return byBuiltIn;
        }

        if (from.IsShared && target.get_Parameter(from.GUID) is { } byGuid)
        {
            return byGuid;
        }

        return target.LookupParameter(from.Definition.Name);
    }
}
