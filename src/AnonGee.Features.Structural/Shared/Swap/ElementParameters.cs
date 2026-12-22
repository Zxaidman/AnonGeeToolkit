using AnonGee.Core.Diagnostics;
using Autodesk.Revit.DB;

namespace AnonGee.Features.Structural.Swap;

/// <summary>
/// Copies instance parameters from an element to the element that replaces it in another
/// category. Shared by Convert Floor and Convert Column.
/// </summary>
/// <remarks>
/// Ported from Convert Slab 1.4.1 (<c>copy_instance_params</c>, <c>find_target_param</c>) and
/// generalised in 3.3.0 so every category swap copies data the same way.
/// </remarks>
internal static class ElementParameters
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

    /// <summary>
    /// Copies every writable instance parameter that has a counterpart; returns the count and the names without one.
    /// </summary>
    /// <param name="source">The element being replaced.</param>
    /// <param name="target">Its replacement.</param>
    /// <param name="toolName">Prefix for log lines.</param>
    /// <param name="alsoSkip">
    /// Further built-in parameter names (enum names) the caller sets itself or must not carry
    /// over, such as placement or the IFC GUID.
    /// </param>
    public static (int Copied, List<string> Missed) CopyInstance(Element source, Element target, string toolName, IReadOnlySet<string>? alsoSkip = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);
        var copied = 0;
        var missed = new List<string>();

        // Phase and workset first: they can cascade onto other values.
        foreach (var parameter in new[] { BuiltInParameter.PHASE_CREATED, BuiltInParameter.PHASE_DEMOLISHED, BuiltInParameter.ELEM_PARTITION_PARAM })
        {
            var from = source.get_Parameter(parameter);
            var to = target.get_Parameter(parameter);
            if (from is { HasValue: true } && to is { IsReadOnly: false } && TryCopy(from, to, toolName))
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
                && IsSkipped(builtIn.ToString(), alsoSkip))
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

            if (TryCopy(from, to, toolName))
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
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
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
    public static bool TryCopy(Parameter from, Parameter to, string toolName)
    {
        ArgumentNullException.ThrowIfNull(from);
        try
        {
            CopyValue(from, to);
            return true;
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            FileLog.Info($"{toolName}: parameter '{from.Definition.Name}' not copied: {ex.Message}");
            return false;
        }
    }

    private static bool IsSkipped(string builtInName, IReadOnlySet<string>? alsoSkip) =>
        Skipped.Contains(builtInName) || (alsoSkip?.Contains(builtInName) ?? false);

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
