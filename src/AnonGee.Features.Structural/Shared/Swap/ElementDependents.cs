using AnonGee.Core.Diagnostics;
using Autodesk.Revit.DB;

namespace AnonGee.Features.Structural.Swap;

/// <summary>What an element's dependents are, by how a category swap treats them.</summary>
/// <remarks>Formerly Convert Floor's <c>SlabDependents</c>; shared by every category swap since 3.3.0.</remarks>
internal sealed class ElementDependents
{
    /// <summary>Rebar, area/path reinforcement, fabric.</summary>
    public List<ElementId> Rebar { get; } = [];

    /// <summary>Tags and other annotation.</summary>
    public List<ElementId> Tags { get; } = [];

    /// <summary>Dimensions.</summary>
    public List<ElementId> Dimensions { get; } = [];

    /// <summary>Opening elements.</summary>
    public List<ElementId> Openings { get; } = [];

    /// <summary>Hosted or face-based family instances: deleted with the source.</summary>
    public List<ElementId> Hosted { get; } = [];

    /// <summary>Parts.</summary>
    public List<ElementId> Parts { get; } = [];

    /// <summary>Slab edges.</summary>
    public List<ElementId> SlabEdges { get; } = [];

    /// <summary>Analytical elements.</summary>
    public List<ElementId> Analytical { get; } = [];
}

/// <summary>Reads an element's dependents and joins before it is replaced, and restores the joins after.</summary>
internal static class SwapReader
{
    private static readonly HashSet<BuiltInCategory> RebarCategories =
    [
        BuiltInCategory.OST_Rebar,
        BuiltInCategory.OST_AreaRein,
        BuiltInCategory.OST_PathRein,
        BuiltInCategory.OST_FabricAreas,
        BuiltInCategory.OST_FabricReinforcement,
    ];

    /// <summary>Sorts the element's dependents by how a swap treats them.</summary>
    public static ElementDependents ClassifyDependents(Element element)
    {
        ArgumentNullException.ThrowIfNull(element);
        var result = new ElementDependents();
        var document = element.Document;
        foreach (var id in element.GetDependentElements(null))
        {
            if (id == element.Id || document.GetElement(id) is not { } dependent || dependent is Sketch or SketchPlane or CurveElement)
            {
                continue;
            }

            var category = dependent.Category;
            var builtIn = category?.BuiltInCategory ?? BuiltInCategory.INVALID;
            if (dependent is Opening)
            {
                result.Openings.Add(id);
            }
            else if (RebarCategories.Contains(builtIn))
            {
                result.Rebar.Add(id);
            }
            else if (builtIn == BuiltInCategory.OST_Parts)
            {
                result.Parts.Add(id);
            }
            else if (builtIn == BuiltInCategory.OST_EdgeSlab)
            {
                result.SlabEdges.Add(id);
            }
            else if (dependent is Dimension)
            {
                result.Dimensions.Add(id);
            }
            else if (category?.CategoryType == CategoryType.Annotation)
            {
                result.Tags.Add(id);
            }
            else if (dependent is FamilyInstance)
            {
                result.Hosted.Add(id);
            }
            else if (dependent.GetType().Name.Contains("Analytical", StringComparison.Ordinal))
            {
                result.Analytical.Add(id);
            }
        }

        return result;
    }

    /// <summary>Every element joined to <paramref name="element"/>, and whether <paramref name="element"/> cuts it.</summary>
    public static List<(ElementId Other, bool SourceCuts)> ReadJoins(Element element)
    {
        ArgumentNullException.ThrowIfNull(element);
        var document = element.Document;
        var joins = new List<(ElementId, bool)>();
        foreach (var id in JoinGeometryUtils.GetJoinedElements(document, element))
        {
            if (document.GetElement(id) is { } other)
            {
                joins.Add((id, JoinGeometryUtils.IsCuttingElementInJoin(document, element, other)));
            }
        }

        return joins;
    }

    /// <summary>Joins <paramref name="element"/> to each recorded neighbour again, with the same cut order.</summary>
    /// <returns>How many joins were restored.</returns>
    public static int RestoreJoins(Element element, IEnumerable<(ElementId Other, bool SourceCuts)> joins, string toolName)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(joins);
        var document = element.Document;
        var restored = 0;
        foreach (var (otherId, sourceCuts) in joins)
        {
            if (document.GetElement(otherId) is not { } other)
            {
                continue;
            }

            try
            {
                if (!JoinGeometryUtils.AreElementsJoined(document, element, other))
                {
                    JoinGeometryUtils.JoinGeometry(document, element, other);
                }

                if (JoinGeometryUtils.IsCuttingElementInJoin(document, element, other) != sourceCuts)
                {
                    JoinGeometryUtils.SwitchJoinOrder(document, element, other);
                }

                restored++;
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException ex)
            {
                FileLog.Info($"{toolName}: join with {otherId.Value} not restored: {ex.Message}");
            }
        }

        return restored;
    }
}
