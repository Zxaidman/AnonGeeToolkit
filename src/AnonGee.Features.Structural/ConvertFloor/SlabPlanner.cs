using AnonGee.Core.Slabs;
using AnonGee.Core.Text;
using AnonGee.Features.Structural.Slabs;
using AnonGee.Features.Structural.Swap;
using Autodesk.Revit.DB;

namespace AnonGee.Features.Structural.ConvertFloor;

/// <summary>A pre-flight plan with the model data the conversion replays. Lives only inside one Revit call.</summary>
internal sealed class SlabPlanContext
{
    /// <summary>The plain-data plan shown to the user.</summary>
    public required SlabConversionPlan Plan { get; init; }

    /// <summary>The source slab.</summary>
    public required Floor Floor { get; init; }

    /// <summary>Its type.</summary>
    public required FloorType SourceType { get; init; }

    /// <summary>The group it is in, if any. Invalid once the group is ungrouped: use <see cref="GroupId"/> after that.</summary>
    public Group? Group { get; init; }

    /// <summary>Id of the group it is in, if any.</summary>
    public long? GroupId { get; init; }

    /// <summary>How the target type is chosen.</summary>
    public TypeResolution? Resolution { get; init; }

    /// <summary>Sketch loops (boundary and sketched openings).</summary>
    public List<CurveLoop> Loops { get; init; } = [];

    /// <summary>Elevation of the sketch.</summary>
    public double BaseZ { get; init; }

    /// <summary>Slope arrow, if any.</summary>
    public Line? SlopeArrow { get; init; }

    /// <summary>Shape edits, if any.</summary>
    public ShapeEdits? Shape { get; init; }

    /// <summary>Dependents by treatment.</summary>
    public ElementDependents Dependents { get; init; } = new();

    /// <summary>Joins and cut order.</summary>
    public List<(ElementId Other, bool SourceCuts)> Joins { get; init; } = [];
}

/// <summary>
/// Decides, per slab, what it becomes and what blocks or survives the conversion, before the
/// model is touched.
/// </summary>
/// <remarks>Ported from Convert Slab 1.4.1 <c>build_plan</c>.</remarks>
internal static class SlabPlanner
{
    /// <summary>Plans the conversion of <paramref name="floor"/>.</summary>
    public static SlabPlanContext Plan(Floor floor, SlabConvertSettings settings)
    {
        var document = floor.Document;
        var kind = SlabCategories.KindOf(floor) ?? throw new ArgumentException("Not a floor or foundation slab.", nameof(floor));
        var sourceType = (FloorType)document.GetElement(floor.GetTypeId());
        var blockers = new List<string>();
        var warnings = new List<string>();
        var infos = new List<string>();

        var group = GroupRecord.GroupOf(floor);
        if (group is not null)
        {
            var typeName = group.GroupType is { } gt ? SlabCategories.TypeName(gt) : "?";
            var count = GroupRecord.InstanceCount(group.GroupType);
            if (!settings.GroupsEnabled)
            {
                blockers.Add($"inside model group '{typeName}' (group handling off)");
            }
            else if (GroupRecord.IsNested(group))
            {
                // Ungrouping an inner group would detach it from its parent, and rebuilding that
                // nesting is not something to attempt silently.
                blockers.Add("inside a NESTED group - ungroup manually first");
            }
            else if (count > 1 && !settings.AllowSplittingGroups)
            {
                blockers.Add($"group '{typeName}' has {count} instances - converting would split the group type (allow splitting groups to convert anyway)");
            }
            else
            {
                infos.Add($"group '{typeName}' ungrouped and rebuilt");
                if (count > 1)
                {
                    warnings.Add($"group type '{typeName}' SPLITS: {Plural.Of(count - 1, "other instance")} keep the original type");
                }

                if (GroupRecord.AttachedDetailCount(group) > 0)
                {
                    warnings.Add("attached detail groups will be lost");
                }
            }
        }

        if (floor.AssemblyInstanceId != ElementId.InvalidElementId)
        {
            blockers.Add("inside an assembly");
        }

        var activeOption = DesignOption.GetActiveDesignOptionId(document);
        var option = floor.DesignOption?.Id ?? ElementId.InvalidElementId;
        if (option != activeOption)
        {
            blockers.Add($"in design option '{floor.DesignOption?.Name ?? "?"}' - activate it first");
        }

        List<CurveLoop> loops = [];
        double baseZ = 0;
        Line? arrow = null;
        ShapeEdits? shape = null;
        if (SlabReader.SketchOf(floor) is not { } sketch)
        {
            blockers.Add("no editable sketch found");
        }
        else
        {
            try
            {
                (loops, baseZ) = SlabReader.ReadProfile(sketch);
                arrow = SlabReader.SlopeArrow(sketch);
                shape = SlabReader.ReadShapeEdits(floor, baseZ);
                if (shape is not null)
                {
                    infos.Add($"{shape.Vertices.Count} shape-edit points");
                }
            }
            catch (Exception ex) when (ex is InvalidOperationException or Autodesk.Revit.Exceptions.ApplicationException)
            {
                blockers.Add(ex.Message);
            }
        }

        var candidates = SlabCategories.TypesOf(document, kind.Opposite()).Select(SlabTypeFactory.Describe).ToList();
        var resolution = SlabTypeResolver.Resolve(SlabTypeFactory.Describe(sourceType), kind, candidates, settings);
        if (resolution.Kind == TypeResolutionKind.Blocked)
        {
            blockers.Add(resolution.Note);
        }
        else
        {
            infos.Add(resolution.Note);
        }

        var dependents = SwapReader.ClassifyDependents(floor);
        var joins = SwapReader.ReadJoins(floor);
        AddLosses(dependents, joins.Count, warnings, infos);

        return new SlabPlanContext
        {
            Plan = new SlabConversionPlan(floor.Id.Value, kind, SlabCategories.TypeName(sourceType), resolution.TargetName, blockers, warnings, infos),
            Floor = floor,
            SourceType = sourceType,
            Group = group,
            GroupId = group?.Id.Value,
            Resolution = resolution.Kind == TypeResolutionKind.Blocked ? null : resolution,
            Loops = loops,
            BaseZ = baseZ,
            SlopeArrow = arrow,
            Shape = shape,
            Dependents = dependents,
            Joins = joins,
        };
    }

    /// <summary>A plan for a slab whose analysis threw: blocked, with the reason.</summary>
    public static SlabConversionPlan Failed(Floor floor, string reason) =>
        new(floor.Id.Value, SlabCategories.KindOf(floor) ?? SlabKind.Floor, SlabCategories.TypeName(floor.Document.GetElement(floor.GetTypeId())), "?",
            [$"analysis failed: {reason}"], [], []);

    private static void AddLosses(ElementDependents d, int joins, List<string> warnings, List<string> infos)
    {
        if (d.Tags.Count > 0)
        {
            warnings.Add($"{Plural.Of(d.Tags.Count, "tag")} will be lost");
        }

        if (d.Dimensions.Count > 0)
        {
            warnings.Add($"{Plural.Of(d.Dimensions.Count, "dimension")} will be lost");
        }

        if (d.Hosted.Count > 0)
        {
            warnings.Add($"{Plural.Of(d.Hosted.Count, "hosted family instance")} will be DELETED");
        }

        if (d.Parts.Count > 0)
        {
            warnings.Add($"{Plural.Of(d.Parts.Count, "part")} will be lost");
        }

        if (d.SlabEdges.Count > 0)
        {
            warnings.Add($"{Plural.Of(d.SlabEdges.Count, "slab edge")} will be lost");
        }

        if (d.Analytical.Count > 0)
        {
            warnings.Add("analytical association will be lost");
        }

        if (d.Rebar.Count > 0)
        {
            infos.Add($"{Plural.Of(d.Rebar.Count, "reinforcement element")} - re-host attempted");
        }

        if (d.Openings.Count > 0)
        {
            infos.Add($"{Plural.Of(d.Openings.Count, "opening")} recreated");
        }

        if (joins > 0)
        {
            infos.Add($"{Plural.Of(joins, "join")} restored");
        }
    }
}
