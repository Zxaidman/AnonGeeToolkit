namespace AnonGee.Core.Bulk;

/// <summary>What deleting one item would take with it.</summary>
/// <param name="Dependents">Elements Revit deletes with it (instances of a type, views on a level...).</param>
/// <param name="UsedBy">Where it is referenced without being deleted with it (views using a filter or template).</param>
/// <param name="Summary">Both, by category, for the window: "12 Walls, 3 Views".</param>
public sealed record ItemImpact(int Dependents, int UsedBy, string Summary)
{
    /// <summary>Nothing depends on it and nothing uses it.</summary>
    public static ItemImpact None { get; } = new(0, 0, "Not used");

    /// <summary>True when deleting it changes nothing else.</summary>
    public bool IsUnused => Dependents == 0 && UsedBy == 0;
}
