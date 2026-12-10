namespace AnonGee.Core.Elements;

/// <summary>One loadable or in-place family and how much of it is placed, as plain data.</summary>
/// <remarks>
/// Filled by <c>AnonGee.Revit.Elements.FamilyUsage.Scan</c>.
/// <para>
/// <see cref="PlacedInstanceCount"/> counts <c>FamilyInstance</c> elements only. A family with no
/// placed instances can still be in use: tag and annotation families (used by tags and by
/// level or grid heads), profile families (used by types), title blocks on no sheet, or
/// families nested in other families. Never treat zero as "safe to delete"; use Revit's own
/// unused-element check (<c>Document.GetUnusedElements</c>) for that.
/// </para>
/// </remarks>
/// <param name="FamilyId">The Family's element id.</param>
/// <param name="Name">Family name.</param>
/// <param name="Category">The family's category name, or "".</param>
/// <param name="IsInPlace">True for an in-place (model-in-place) family.</param>
/// <param name="TypeCount">Number of types (symbols) the family has.</param>
/// <param name="PlacedInstanceCount">Number of placed <c>FamilyInstance</c> elements of any of its types.</param>
/// <param name="InstanceIds">The placed instances' ids, in id order.</param>
public sealed record FamilyUsageInfo(
    long FamilyId,
    string Name,
    string Category,
    bool IsInPlace,
    int TypeCount,
    int PlacedInstanceCount,
    IReadOnlyList<long> InstanceIds)
{
    /// <summary>True when no instance of the family is placed (see the remarks: not the same as unused).</summary>
    public bool HasNoPlacedInstances => PlacedInstanceCount == 0;
}
