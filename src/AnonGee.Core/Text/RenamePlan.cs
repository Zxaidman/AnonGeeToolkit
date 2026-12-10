namespace AnonGee.Core.Text;

/// <summary>One rename the plan proposes.</summary>
/// <param name="Id">The element id value.</param>
/// <param name="OldName">The name today.</param>
/// <param name="NewName">The name after the rename.</param>
public sealed record RenameStep(long Id, string OldName, string NewName);

/// <summary>Where Revit requires names to be unique.</summary>
public enum NameScope
{
    /// <summary>Unique across the kind: views, levels, materials, patterns.</summary>
    Unique,

    /// <summary>Unique within one <see cref="NamedItem.Detail"/>: type names within their family.</summary>
    UniqueWithinDetail,

    /// <summary>Duplicates allowed: room names.</summary>
    Free,
}

/// <summary>
/// Works out, before anything touches the model, which names the rename rules would
/// change and which of those would collide with another name.
/// </summary>
/// <remarks>
/// Revit refuses a duplicate name with an exception. Detecting collisions up front
/// lets the window say "3 would duplicate an existing name" instead of reporting
/// them as unexplained skips. Names are compared case-insensitively, as Revit does.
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

    /// <summary>Builds the plan for one find-and-replace over every item.</summary>
    public static RenamePlan Create(IEnumerable<NamedItem> items, string find, string replacement, bool matchCase)
    {
        ArgumentNullException.ThrowIfNull(items);
        var all = items.ToList();
        return Create(all, all, new RenameRules { Find = find ?? string.Empty, Replace = replacement ?? throw new ArgumentNullException(nameof(replacement)), MatchCase = matchCase });
    }

    /// <summary>Builds the plan for <paramref name="rules"/> over <paramref name="selected"/>.</summary>
    /// <param name="all">Every item of the kind: their names count as taken.</param>
    /// <param name="selected">The items to rename, in order (the running number follows it).</param>
    /// <param name="rules">The rename rules.</param>
    /// <param name="scope">Where names must be unique.</param>
    public static RenamePlan Create(
        IEnumerable<NamedItem> all, IEnumerable<NamedItem> selected, RenameRules rules, NameScope scope = NameScope.Unique)
    {
        ArgumentNullException.ThrowIfNull(all);
        ArgumentNullException.ThrowIfNull(selected);
        ArgumentNullException.ThrowIfNull(rules);

        var candidates = new List<(NamedItem Item, RenameStep Step)>();
        var index = 0;
        foreach (var item in selected)
        {
            var newName = rules.Apply(item.Name, index++);
            // Unchanged, or only trimmed: not a rename the user asked for.
            if (!string.Equals(newName, item.Name, StringComparison.Ordinal)
                && !string.Equals(newName, item.Name.Trim(), StringComparison.Ordinal))
            {
                candidates.Add((item, new RenameStep(item.Id, item.Name, newName)));
            }
        }

        // Every current name counts as taken, including the names of elements that
        // are themselves being renamed: renames run one at a time, so "a" -> "aa"
        // would fail while "aa" still exists. Reporting that as a collision is
        // clearer than an unexplained skip. A case-only change of an element's own
        // name ("beam" -> "Beam") is allowed.
        string Key(string detail, string name) => scope == NameScope.UniqueWithinDetail ? detail + "\u001f" + name : name;
        var taken = new HashSet<string>(all.Select(i => Key(i.Detail, i.Name)), StringComparer.OrdinalIgnoreCase);
        var claimed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var steps = new List<RenameStep>();
        var collisions = new List<RenameStep>();
        foreach (var (item, step) in candidates)
        {
            var ownName = string.Equals(step.NewName, step.OldName, StringComparison.OrdinalIgnoreCase);
            var key = Key(item.Detail, step.NewName);
            var free = step.NewName.Length > 0
                && (scope == NameScope.Free || ((ownName || !taken.Contains(key)) && claimed.Add(key)));
            (free ? steps : collisions).Add(step);
        }

        return new RenamePlan(steps, collisions);
    }
}
