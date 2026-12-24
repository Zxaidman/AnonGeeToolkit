namespace AnonGee.Core.ColumnWall;

/// <summary>
/// One element built over a grouped original in <see cref="GroupMode.Guided"/> mode, waiting for
/// the user to finish the swap in Edit Group.
/// </summary>
/// <param name="DocumentTitle">Title of the model it belongs to.</param>
/// <param name="DocumentPath">Path of that model (empty when never saved).</param>
/// <param name="GroupTypeName">The group type to edit.</param>
/// <param name="OldUniqueId">The original member, to be deleted in Edit Group.</param>
/// <param name="NewUniqueId">The new element, to be added to the group.</param>
/// <param name="Label">"Column 12345 → Wall 67890", for the check list.</param>
/// <param name="ViewUniqueId">The isolated 3D view made for the group, or null.</param>
public sealed record GroupGuideEntry(string DocumentTitle, string DocumentPath, string GroupTypeName, string OldUniqueId, string NewUniqueId, string Label, string? ViewUniqueId);

/// <summary>Guided group swaps still open, remembered between sessions so Check groups works after a restart.</summary>
public sealed class GroupGuideState
{
    /// <summary>Open entries, across models.</summary>
    public List<GroupGuideEntry> Entries { get; set; } = [];
}

/// <summary>Where one guided swap stands, as read back from the model.</summary>
/// <param name="Entry">The swap.</param>
/// <param name="OldStillThere">The original still exists: delete it in Edit Group.</param>
/// <param name="NewMissing">The new element was deleted.</param>
/// <param name="NewInGroup">The new element is now a member of a group.</param>
public sealed record GroupGuideStatus(GroupGuideEntry Entry, bool OldStillThere, bool NewMissing, bool NewInGroup)
{
    /// <summary>The swap is finished: old gone, new in the group.</summary>
    public bool IsDone => !OldStillThere && !NewMissing && NewInGroup;

    /// <summary>What is left to do, in plain words.</summary>
    public string Todo => IsDone
        ? "done"
        : string.Join("; ", new[]
        {
            OldStillThere ? "old element still in the model: DELETE it in Edit Group (Remove only takes it out of the group)" : null,
            NewMissing ? "new element was deleted: run the swap again" : null,
            !NewMissing && !NewInGroup ? "new element not in the group yet: Edit Group, Add, pick it, Finish" : null,
        }.Where(s => s is not null));
}

/// <summary>The written steps that finish a guided group swap.</summary>
public static class GroupGuideText
{
    /// <summary>Step-by-step instructions for finishing <paramref name="count"/> swaps in group type <paramref name="groupTypeName"/>.</summary>
    public static IReadOnlyList<string> Steps(string groupTypeName, int count) =>
    [
        $"FINISH THE SWAP IN EDIT GROUP ('{groupTypeName}', {count} element(s)). The Revit API cannot edit a group, so these steps are yours:",
        "  1. Open the 3D view made for this group: only the group and the new elements show. OLD members are red and see-through, NEW elements are solid green.",
        "     Use Select old / Select new in Convert Column, or Tab through the overlap, to pick them. Then select the group and press Edit Group.",
        "  2. Inside Edit Group, select the OLD members listed below and press DELETE. Do not use Remove: Remove takes them out of the group but leaves them in the model.",
        "  3. Still inside, press Add, pick the NEW elements listed below (they sit exactly over the old ones), then Finish.",
        "  4. Every other instance of the group updates by itself, mirrored ones included.",
        "  5. Instances that had EXCLUDED one of the old members now show the new one: exclude it there again.",
        "  6. Back in Convert Column, press Check groups. When nothing is left, it offers to delete the 3D view.",
    ];
}
