namespace AnonGee.Core.Text;

/// <summary>One rename the plan proposes.</summary>
/// <param name="Id">The element id value.</param>
/// <param name="OldName">The name today.</param>
/// <param name="NewName">The name after the rename.</param>
public sealed record RenameStep(long Id, string OldName, string NewName);

/// <summary>
/// Works out, before anything touches the model, which names a find-and-replace
/// would change and which of those would collide with another name.
/// </summary>
/// <remarks>
/// Revit refuses a duplicate name with an exception. Detecting collisions up front
/// lets the window say "3 would duplicate an existing name" instead of reporting
/// them as unexplained skips. Names are compared case-insensitively, as Revit does
/// for fill patterns, line patterns and line styles.
/// </remarks>
public sealed class RenamePlan
{
    private RenamePlan(IReadOnlyList<RenameStep> steps, IReadOnlyList<RenameStep> collisions)
    {
        Steps = steps;
        Collisions = collisions;
    }

    /// <summary>Renames that are safe to attempt.</summary>
    public IReadOnlyList<RenameStep> Steps { get; }

    /// <summary>Renames left out because the new name is empty or already taken.</summary>
    public IReadOnlyList<RenameStep> Collisions { get; }

    /// <summary>True when nothing would change.</summary>
    public bool IsEmpty => Steps.Count == 0 && Collisions.Count == 0;

    /// <summary>Builds the plan for one find-and-replace over <paramref name="items"/>.</summary>
    public static RenamePlan Create(IEnumerable<NamedItem> items, string find, string replacement, bool matchCase)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(replacement);

        var all = items.ToList();
        var candidates = new List<RenameStep>();
        foreach (var item in all)
        {
            var (result, changed) = NameReplacer.Replace(item.Name, find, replacement, matchCase);
            var newName = result.Trim(); // Revit rejects leading/trailing spaces in names.
            if (changed && !string.Equals(newName, item.Name, StringComparison.Ordinal))
            {
                candidates.Add(new RenameStep(item.Id, item.Name, newName));
            }
        }

        // Every current name counts as taken, including the names of elements that
        // are themselves being renamed: renames run one at a time, so "a" -> "aa"
        // would fail while "aa" still exists. Reporting that as a collision is
        // clearer than an unexplained skip. A case-only change of an element's own
        // name ("beam" -> "Beam") is allowed.
        var taken = new HashSet<string>(all.Select(i => i.Name), StringComparer.OrdinalIgnoreCase);
        var claimed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var steps = new List<RenameStep>();
        var collisions = new List<RenameStep>();
        foreach (var step in candidates)
        {
            var ownName = string.Equals(step.NewName, step.OldName, StringComparison.OrdinalIgnoreCase);
            var free = step.NewName.Length > 0
                && (ownName || !taken.Contains(step.NewName))
                && claimed.Add(step.NewName);
            (free ? steps : collisions).Add(step);
        }

        return new RenamePlan(steps, collisions);
    }
}
