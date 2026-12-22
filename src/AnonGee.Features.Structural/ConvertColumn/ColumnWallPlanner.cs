using AnonGee.Core.ColumnWall;
using AnonGee.Core.Slabs;
using AnonGee.Features.Structural.Swap;
using Autodesk.Revit.DB;

namespace AnonGee.Features.Structural.ConvertColumn;

/// <summary>A pre-flight plan with the model data the conversion replays. Lives only inside one Revit call.</summary>
internal sealed class ColumnWallPlanContext
{
    /// <summary>The plain-data plan shown to the user.</summary>
    public required ColumnWallPlan Plan { get; init; }

    /// <summary>The source column or wall.</summary>
    public required Element Source { get; init; }

    /// <summary>Its plan section.</summary>
    public PlanSection Section { get; init; }

    /// <summary>Its base and top.</summary>
    public required VerticalExtent Extent { get; init; }

    /// <summary>Its structural material, or invalid.</summary>
    public ElementId MaterialId { get; init; } = ElementId.InvalidElementId;

    /// <summary>How the target type is chosen; null when blocked.</summary>
    public TypeResolution? Resolution { get; init; }

    /// <summary>The target column type has its sides the other way round: turn it by 90°.</summary>
    public bool QuarterTurn { get; init; }

    /// <summary>The group it is in (guided mode only).</summary>
    public Group? Group { get; init; }

    /// <summary>Joins and cut order.</summary>
    public List<(ElementId Other, bool SourceCuts)> Joins { get; init; } = [];
}

/// <summary>
/// Decides, per column or wall, what it becomes and what blocks or survives the swap, before the
/// model is touched.
/// </summary>
/// <remarks>
/// Version 1 scope (agreed 2026-12-22): elements with rebar, tags, dimensions, hosted instances or
/// parts are skipped and reported until re-hosting lands; so are grouped and copy/monitor
/// elements, except in the guided group mode, which deletes nothing.
/// </remarks>
internal static class ColumnWallPlanner
{
    /// <summary>Plans the swap of <paramref name="element"/>.</summary>
    /// <param name="element">A structural column or basic wall.</param>
    /// <param name="settings">Options.</param>
    /// <param name="guidedGroupId">In guided mode, the one group instance this run works on.</param>
    /// <param name="wallTypes">Every basic wall type (read once per run).</param>
    /// <param name="columnTypes">Every rectangular column type (read once per run).</param>
    public static ColumnWallPlanContext Plan(Element element, ColumnWallSettings settings, ElementId? guidedGroupId, IReadOnlyList<WallTypeInfo> wallTypes, IReadOnlyList<ColumnTypeInfo> columnTypes)
    {
        var document = element.Document;
        var kind = ColumnWallReader.KindOf(element) ?? throw new ArgumentException("Not a structural column or basic wall.", nameof(element));
        var guided = settings.GroupMode == GroupMode.Guided;
        var blockers = new List<string>();
        var warnings = new List<string>();
        var infos = new List<string>();

        var group = CheckGroup(element, settings, guidedGroupId, blockers, infos);

        if (element.AssemblyInstanceId != ElementId.InvalidElementId)
        {
            blockers.Add("inside an assembly");
        }

        if (element.IsMonitoringLinkElement() || element.IsMonitoringLocalElement())
        {
            blockers.Add("copy/monitored - out of scope for now");
        }

        var activeOption = DesignOption.GetActiveDesignOptionId(document);
        if ((element.DesignOption?.Id ?? ElementId.InvalidElementId) != activeOption)
        {
            blockers.Add($"in design option '{element.DesignOption?.Name ?? "?"}' - activate it first");
        }

        // Geometry and target type.
        PlanSection section = default;
        VerticalExtent extent;
        ElementId material;
        TypeResolution? resolution = null;
        var quarterTurn = false;
        var sourceType = ColumnWallReader.TypeName(element);
        if (element is FamilyInstance column)
        {
            extent = ColumnWallReader.ColumnExtent(column);
            material = ColumnWallReader.ColumnMaterial(column);
            if (extent.TopLevelId == ElementId.InvalidElementId)
            {
                blockers.Add("column has no top level");
            }

            if (ColumnWallReader.ReadColumnSection(column, settings.RectangularTolerance, out var why) is { } read)
            {
                section = read.Section;
                if (ColumnWallRules.ColumnBlocker(section, settings) is { } ratio)
                {
                    blockers.Add(ratio);
                }
                else
                {
                    var wall = ColumnWallGeometry.WallFrom(section);
                    resolution = ColumnWallTypes.ResolveWall(wall.Thickness, ColumnWallReader.MaterialName(document, material), sourceType, wallTypes, settings);
                    infos.Add($"{ColumnWallTypes.Mm(section.LongSide)} x {ColumnWallTypes.Mm(section.ShortSide)} mm becomes a {ColumnWallTypes.Mm(wall.Length)} mm wall, {ColumnWallTypes.Mm(wall.Thickness)} thick");
                }
            }
            else
            {
                blockers.Add(why ?? "section not readable");
            }
        }
        else
        {
            var wall = (Wall)element;
            extent = ColumnWallReader.WallExtent(wall);
            material = ColumnWallReader.WallTypeMaterial(wall.WallType);
            CheckWallShape(wall, blockers, warnings);
            if (ColumnWallReader.ReadWallSection(wall, out var why) is { } read)
            {
                section = read;
                if (ColumnWallRules.WallBlocker(section.Width, section.Depth, settings) is { } tooLong)
                {
                    blockers.Add(tooLong);
                }
                else
                {
                    (resolution, quarterTurn) = ColumnWallTypes.ResolveColumn(section.Width, section.Depth, ColumnWallReader.MaterialName(document, material), sourceType, columnTypes, settings);
                    infos.Add($"{ColumnWallTypes.Mm(section.Width)} x {ColumnWallTypes.Mm(section.Depth)} mm column");
                }
            }
            else
            {
                blockers.Add(why ?? "footprint not readable");
            }
        }

        if (resolution is { Kind: TypeResolutionKind.Blocked } blocked)
        {
            blockers.Add(blocked.Note);
            resolution = null;
        }
        else if (resolution is not null)
        {
            infos.Add(resolution.Note);
        }

        // Dependents. Nothing is re-hosted in version 1, so anything that would die with the
        // original blocks it; in guided mode nothing is deleted, so they are warnings instead.
        var dependents = SwapReader.ClassifyDependents(element);
        AddDependents(dependents, guided ? warnings : blockers, guided);
        if (ColumnWallReader.HasAnalytical(element))
        {
            warnings.Add("analytical association is not carried over");
        }

        var framing = ColumnWallReader.FramingTouching(element);
        if (framing > 0)
        {
            warnings.Add($"{framing} beam(s) frame into it - check their ends after the swap");
        }

        var joins = SwapReader.ReadJoins(element);
        if (joins.Count > 0)
        {
            infos.Add($"{joins.Count} join(s) restored");
        }

        if (element.Pinned)
        {
            infos.Add("pin restored");
        }

        return new ColumnWallPlanContext
        {
            Plan = new ColumnWallPlan(element.Id.Value, kind, sourceType, resolution?.TargetName ?? "?", blockers, warnings, infos),
            Source = element,
            Section = section,
            Extent = extent,
            MaterialId = material,
            Resolution = blockers.Count == 0 ? resolution : null,
            QuarterTurn = quarterTurn,
            Group = group,
            Joins = joins,
        };
    }

    /// <summary>A plan for an element whose analysis threw: blocked, with the reason.</summary>
    public static ColumnWallPlan Failed(Element element, string reason) =>
        new(element.Id.Value, ColumnWallReader.KindOf(element) ?? ColumnWallKind.Column, ColumnWallReader.TypeName(element), "?", [$"analysis failed: {reason}"], [], []);

    /// <summary>The group a guided run works on: the group of the first grouped element, by selection order.</summary>
    public static ElementId? FirstGroup(IEnumerable<Element> elements) =>
        elements.Select(e => e.GroupId).FirstOrDefault(id => id != ElementId.InvalidElementId);

    private static Group? CheckGroup(Element element, ColumnWallSettings settings, ElementId? guidedGroupId, List<string> blockers, List<string> infos)
    {
        var group = element.GroupId != ElementId.InvalidElementId ? element.Document.GetElement(element.GroupId) as Group : null;
        if (settings.GroupMode == GroupMode.Skip)
        {
            if (group is not null)
            {
                blockers.Add($"inside model group '{group.GroupType?.Name ?? "?"}' (Groups: skip)");
            }

            return null;
        }

        if (group is null)
        {
            blockers.Add("not in a group (Groups: grouped elements only)");
            return null;
        }

        if (group.GroupId != ElementId.InvalidElementId)
        {
            blockers.Add("inside a NESTED group - not supported yet");
            return null;
        }

        if (guidedGroupId is { } chosen && chosen != group.Id)
        {
            blockers.Add($"in another group instance ({group.Id.Value}); one group per run - the first selected is '{group.Document.GetElement(chosen)?.Name ?? "?"}'");
            return null;
        }

        infos.Add($"built over its member of group '{group.GroupType?.Name ?? "?"}'; finish in Edit Group");
        return group;
    }

    private static void CheckWallShape(Wall wall, List<string> blockers, List<string> warnings)
    {
        if (wall.IsStackedWall)
        {
            blockers.Add("stacked wall");
        }

        if (wall.SketchId != ElementId.InvalidElementId)
        {
            blockers.Add("edited profile");
        }

        var inserts = wall.FindInserts(true, true, true, true);
        if (inserts.Count > 0)
        {
            blockers.Add($"{inserts.Count} insert(s) (doors, windows, openings)");
        }

        if (wall.get_Parameter(BuiltInParameter.WALL_TOP_IS_ATTACHED)?.AsInteger() == 1
            || wall.get_Parameter(BuiltInParameter.WALL_BOTTOM_IS_ATTACHED)?.AsInteger() == 1)
        {
            warnings.Add("top or base attachment is not carried over");
        }

        if (wall.get_Parameter(BuiltInParameter.WALL_HEIGHT_TYPE)?.AsElementId() == ElementId.InvalidElementId)
        {
            warnings.Add("unconnected height: the column's top is set as an offset from its base level");
        }
    }

    private static void AddDependents(ElementDependents d, List<string> into, bool guided)
    {
        var tail = guided ? " - lost when you delete the old element" : " - not re-hosted in this version";
        void Add(int count, string what)
        {
            if (count > 0)
            {
                into.Add($"{count} {what}{tail}");
            }
        }

        Add(d.Rebar.Count, "reinforcement element(s)");
        Add(d.Tags.Count, "tag(s)");
        Add(d.Dimensions.Count, "dimension(s)");
        Add(d.Hosted.Count, "hosted instance(s)");
        Add(d.Parts.Count, "part(s)");
    }
}
