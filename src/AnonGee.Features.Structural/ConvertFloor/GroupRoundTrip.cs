using AnonGee.Core.Diagnostics;
using AnonGee.Core.Text;
using AnonGee.Features.Structural.Slabs;
using Autodesk.Revit.DB;

namespace AnonGee.Features.Structural.ConvertFloor;

/// <summary>
/// Everything needed to put a model group back together after its slabs were converted.
/// </summary>
/// <remarks>
/// <para>Ported from Convert Slab 1.4.0 (<c>GroupRecord</c>, <c>ungroup_records</c>, <c>regroup_record</c>).</para>
/// <para>
/// There is no API to edit a group's definition in place (no "Edit Group" mode), so the only
/// route is UngroupMembers → convert → NewGroup. A group type with ONE placed instance
/// round-trips cleanly: ungroup, convert, regroup the same members, delete the now-unused old
/// type and take its name back. A type with SEVERAL instances does not: the other instances
/// keep the floors, and regrouping makes a NEW type, so the group type splits. That is the
/// shape of the API, which is why multi-instance groups are blocked unless the user opts in.
/// </para>
/// </remarks>
internal sealed class GroupRecord
{
    private GroupRecord(Group group)
    {
        Id = group.Id;
        var type = group.GroupType;
        TypeId = type?.Id ?? ElementId.InvalidElementId;
        TypeName = type is null ? "?" : SlabCategories.TypeName(type);
        Pinned = group.Pinned;
    }

    /// <summary>The group instance.</summary>
    public ElementId Id { get; }

    /// <summary>Its group type.</summary>
    public ElementId TypeId { get; }

    /// <summary>Its group type's name, reclaimed after regrouping.</summary>
    public string TypeName { get; }

    /// <summary>Whether it was pinned.</summary>
    public bool Pinned { get; }

    /// <summary>Members captured when ungrouping.</summary>
    public List<ElementId> Members { get; private set; } = [];

    /// <summary>The rebuilt group, once regrouped.</summary>
    public ElementId? Regrouped { get; private set; }

    /// <summary>What went wrong or differs, for the report.</summary>
    public List<string> Notes { get; } = [];

    /// <summary>The immediate parent group of <paramref name="element"/>, or null.</summary>
    public static Group? GroupOf(Element element) =>
        element.GroupId != ElementId.InvalidElementId ? element.Document.GetElement(element.GroupId) as Group : null;

    /// <summary>True when <paramref name="group"/> is itself inside a group.</summary>
    public static bool IsNested(Group group) => group.GroupId != ElementId.InvalidElementId;

    /// <summary>How many instances of <paramref name="type"/> are placed.</summary>
    public static int InstanceCount(GroupType? type) => type?.Groups.Size ?? 0;

    /// <summary>How many attached detail group types <paramref name="group"/> has (they do not survive ungrouping).</summary>
    public static int AttachedDetailCount(Group group) => group.GetAvailableAttachedDetailGroupTypeIds().Count;

    /// <summary>Records <paramref name="group"/> before it is ungrouped.</summary>
    public static GroupRecord Of(Group group) => new(group);

    /// <summary>Ungroups, capturing the members. Returns the failure message, or null.</summary>
    public string? Ungroup(Document document)
    {
        if (document.GetElement(Id) is not Group group)
        {
            return "group no longer exists";
        }

        try
        {
            group.Pinned = false;
            Members = group.UngroupMembers().ToList();
            return null;
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            return ex.Message;
        }
    }

    /// <summary>Rebuilds the group from its members, with converted slabs' new ids substituted in.</summary>
    /// <returns>False when nothing could be regrouped; <see cref="Notes"/> says why.</returns>
    public bool Regroup(Document document, IReadOnlyDictionary<long, ElementId> replacements)
    {
        var ids = new List<ElementId>();
        var seen = new HashSet<long>();
        var dropped = 0;
        foreach (var old in Members)
        {
            var id = replacements.TryGetValue(old.Value, out var replacement) ? replacement : old;
            if (!seen.Add(id.Value))
            {
                continue;
            }

            if (document.GetElement(id) is null)
            {
                dropped++;
                continue;
            }

            ids.Add(id);
        }

        if (ids.Count == 0)
        {
            Notes.Add("no surviving members - not regrouped");
            return false;
        }

        if (dropped > 0)
        {
            Notes.Add($"{Plural.Of(dropped, "member")} vanished before regrouping");
        }

        Group group;
        try
        {
            group = document.Create.NewGroup(ids);
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            Notes.Add($"regroup failed: {ex.Message}");
            return false;
        }

        Regrouped = group.Id;

        // Reclaim the original name. The old type lingers with no instances once the last one is
        // ungrouped and would block the rename, so remove it first, but only once it is unused.
        if (document.GetElement(TypeId) is GroupType oldType && InstanceCount(oldType) == 0)
        {
            try
            {
                document.Delete(oldType.Id);
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException ex)
            {
                FileLog.Info($"Convert Floor: old group type '{TypeName}' not deleted: {ex.Message}");
            }
        }

        try
        {
            group.GroupType.Name = TypeName;
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException)
        {
            Notes.Add($"kept generated name '{SlabCategories.TypeName(group.GroupType)}' - '{TypeName}' was taken");
        }

        if (Pinned)
        {
            group.Pinned = true;
        }

        return true;
    }
}
