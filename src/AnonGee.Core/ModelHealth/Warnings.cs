namespace AnonGee.Core.ModelHealth;

/// <summary>One Revit warning as plain data (from <c>Document.GetWarnings</c>).</summary>
/// <param name="DefinitionId">The failure definition's GUID, the warning's type; "" when unknown.</param>
/// <param name="Description">Revit's text, for example "Highlighted walls overlap.".</param>
/// <param name="Severity">"Warning", "Error"...</param>
/// <param name="FailingIds">The elements the warning names.</param>
/// <param name="AdditionalIds">Further elements involved.</param>
public sealed record WarningRecord(
    string DefinitionId,
    string Description,
    string Severity,
    IReadOnlyList<long> FailingIds,
    IReadOnlyList<long> AdditionalIds);

/// <summary>All warnings of one type.</summary>
/// <param name="Description">Revit's text for the type.</param>
/// <param name="Severity">Severity of the type.</param>
/// <param name="Count">How many warnings of this type.</param>
/// <param name="ElementIds">Every element involved, failing and additional, without repeats, in id order.</param>
public sealed record WarningGroup(string Description, string Severity, int Count, IReadOnlyList<long> ElementIds)
{
    /// <summary>Number of distinct elements involved.</summary>
    public int ElementCount => ElementIds.Count;
}

/// <summary>Groups warnings by type.</summary>
public static class WarningGrouping
{
    /// <summary>
    /// One group per warning type (definition id, else text), most frequent first, then by text.
    /// </summary>
    public static IReadOnlyList<WarningGroup> Group(IEnumerable<WarningRecord> warnings)
    {
        ArgumentNullException.ThrowIfNull(warnings);
        return warnings
            .GroupBy(w => (Key: string.IsNullOrEmpty(w.DefinitionId) ? w.Description : w.DefinitionId, Text: w.Description.Trim()))
            .Select(g => new WarningGroup(
                g.Key.Text,
                g.First().Severity,
                g.Count(),
                g.SelectMany(w => w.FailingIds.Concat(w.AdditionalIds)).Distinct().Order().ToList()))
            .OrderByDescending(g => g.Count)
            .ThenBy(g => g.Description, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }
}
