namespace AnonGee.Core.Filters;

/// <summary>Where <see cref="FilterRuleSet.Reorder"/> moves a block of rules.</summary>
public enum MoveDestination
{
    /// <summary>One place up.</summary>
    Up,

    /// <summary>One place down.</summary>
    Down,

    /// <summary>Straight to the top, keeping the block's own order.</summary>
    Top,

    /// <summary>Straight to the bottom, keeping the block's own order.</summary>
    Bottom,
}

/// <summary>One list row: a rule and every identical copy of it across the stores.</summary>
/// <param name="Rule">The copy the editor loads (the first one).</param>
/// <param name="Copies">Every copy, the first included.</param>
public sealed record GroupedRule(FilterRule Rule, IReadOnlyList<FilterRule> Copies);

/// <summary>
/// The saved rules, in the order the panel draws their buttons.
/// </summary>
/// <remarks>
/// Ported from <c>RuleSet</c> in <c>lib/anongee_filterrules/rules.py</c>. Names are not unique
/// and are not made unique: the id identifies a rule, and a machine rule and a project rule may
/// share a name; both are shown with their source marked rather than one quietly winning.
/// </remarks>
public sealed class FilterRuleSet : IReadOnlyList<FilterRule>
{
    private List<FilterRule> _rules;

    /// <summary>Creates a set; orders are renumbered to list position.</summary>
    public FilterRuleSet(IEnumerable<FilterRule>? rules = null)
    {
        _rules = (rules ?? []).ToList();
        Renumber();
    }

    /// <inheritdoc />
    public int Count => _rules.Count;

    /// <inheritdoc />
    public FilterRule this[int index] => _rules[index];

    /// <inheritdoc />
    public IEnumerator<FilterRule> GetEnumerator() => _rules.GetEnumerator();

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Appends <paramref name="rule"/> and returns it.</summary>
    public FilterRule Add(FilterRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        _rules.Add(rule);
        Renumber();
        return rule;
    }

    /// <summary>The rule with <paramref name="ruleId"/>, or null.</summary>
    public FilterRule? Find(string? ruleId) => _rules.FirstOrDefault(r => r.Id == ruleId);

    /// <summary>Removes a rule. True if something was removed.</summary>
    public bool Remove(string? ruleId)
    {
        var rule = Find(ruleId);
        if (rule is null)
        {
            return false;
        }

        _rules.Remove(rule);
        Renumber();
        return true;
    }

    /// <summary>
    /// A copy with a new id and a name that says it is a copy ("X copy", then "X copy (2)"),
    /// or null if there is nothing to copy.
    /// </summary>
    public FilterRule? Duplicate(string? ruleId)
    {
        var original = Find(ruleId);
        if (original is null)
        {
            return null;
        }

        var copy = original.Clone();
        copy.Id = FilterRule.NewId();
        copy.Name = FreeName($"{original.Name} copy");
        return Add(copy);
    }

    /// <summary>Moves a rule to <paramref name="position"/>, clamped into range. True if moved.</summary>
    public bool Move(string? ruleId, int position)
    {
        var rule = Find(ruleId);
        if (rule is null)
        {
            return false;
        }

        _rules.Remove(rule);
        _rules.Insert(Math.Clamp(position, 0, _rules.Count), rule);
        Renumber();
        return true;
    }

    /// <summary>
    /// Adds every rule in <paramref name="incoming"/> and stamps it with <paramref name="source"/>.
    /// Returns how many were added and how many had to be renamed.
    /// </summary>
    /// <remarks>
    /// Nothing already here is ever replaced. A rule set arriving from someone else is a gift,
    /// not an instruction: it cannot silently redefine a rule its recipient has been using. Every
    /// incoming rule gets a new id (two people's sets are generated independently) and a free
    /// name if the name is taken. Importing the same file twice is noisy on purpose.
    /// </remarks>
    public (int Added, int Renamed) Merge(IEnumerable<FilterRule> incoming, string source = "")
    {
        ArgumentNullException.ThrowIfNull(incoming);
        int added = 0, renamed = 0;
        foreach (var rule in incoming.ToList())
        {
            var copy = rule.Clone();
            copy.Id = FilterRule.NewId();
            var free = FreeName(copy.Name);
            if (FilterNames.Key(free) != FilterNames.Key(copy.Name))
            {
                renamed++;
                copy.Name = free;
            }

            copy.Source = source;
            Add(copy);
            added++;
        }

        return (added, renamed);
    }

    /// <summary>
    /// One row per distinct rule, with every identical copy of it (same <see cref="FilterRule.Fingerprint"/>).
    /// </summary>
    /// <remarks>
    /// A set can hold the same rule twice (the machine store and a shared file both have it).
    /// Showing both reads as a broken list; one row badged with every store is equally honest.
    /// The moment the copies differ they are different rules again and get a row each.
    /// </remarks>
    public IReadOnlyList<GroupedRule> Grouped()
    {
        var seen = new Dictionary<string, List<FilterRule>>(StringComparer.Ordinal);
        var rows = new List<(FilterRule Rule, List<FilterRule> Copies)>();
        foreach (var rule in _rules)
        {
            var mark = rule.Fingerprint();
            if (seen.TryGetValue(mark, out var copies))
            {
                copies.Add(rule);
                continue;
            }

            copies = [rule];
            seen[mark] = copies;
            rows.Add((rule, copies));
        }

        return rows.Select(r => new GroupedRule(r.Rule, r.Copies)).ToList();
    }

    /// <summary>
    /// Moves several rules as a block. True if anything moved.
    /// </summary>
    /// <remarks>
    /// The selection keeps its own relative order wherever it lands. A non-contiguous selection
    /// steps by swapping each chosen rule with its unchosen neighbour, walking top-down to go up
    /// and bottom-up to go down, so a chosen rule against another chosen one is not dragged
    /// through it. Ids not in the set are ignored: the window's selection and the rules on disk
    /// can disagree for one redraw.
    /// </remarks>
    public bool Reorder(IEnumerable<string> ruleIds, MoveDestination where)
    {
        var wanted = new HashSet<string>(ruleIds ?? [], StringComparer.Ordinal);
        var chosen = _rules.Where(r => wanted.Contains(r.Id)).ToList();
        if (chosen.Count == 0 || chosen.Count == _rules.Count)
        {
            return false; // Everything selected: every destination is the order it is in.
        }

        List<FilterRule> ordered;
        switch (where)
        {
            case MoveDestination.Top:
                ordered = [.. chosen, .. _rules.Where(r => !wanted.Contains(r.Id))];
                break;
            case MoveDestination.Bottom:
                ordered = [.. _rules.Where(r => !wanted.Contains(r.Id)), .. chosen];
                break;
            case MoveDestination.Up:
            case MoveDestination.Down:
                var step = where == MoveDestination.Up ? -1 : 1;
                ordered = [.. _rules];
                var positions = step < 0
                    ? Enumerable.Range(0, ordered.Count)
                    : Enumerable.Range(0, ordered.Count).Reverse();
                foreach (var index in positions)
                {
                    if (!wanted.Contains(ordered[index].Id))
                    {
                        continue;
                    }

                    var target = index + step;
                    if (target < 0 || target >= ordered.Count || wanted.Contains(ordered[target].Id))
                    {
                        continue; // At the edge, or blocked by another chosen rule.
                    }

                    (ordered[index], ordered[target]) = (ordered[target], ordered[index]);
                }

                break;
            default:
                return false;
        }

        if (ordered.Select(r => r.Id).SequenceEqual(_rules.Select(r => r.Id)))
        {
            return false;
        }

        _rules = ordered;
        Renumber();
        return true;
    }

    /// <summary>Removes several rules. Returns how many actually went.</summary>
    public int RemoveMany(IEnumerable<string> ruleIds)
    {
        var wanted = new HashSet<string>(ruleIds ?? [], StringComparer.Ordinal);
        var keep = _rules.Where(r => !wanted.Contains(r.Id)).ToList();
        var gone = _rules.Count - keep.Count;
        if (gone > 0)
        {
            _rules = keep;
            Renumber();
        }

        return gone;
    }

    /// <summary>Every problem of every rule.</summary>
    public IReadOnlyList<string> Problems() => _rules.SelectMany(r => r.Problems()).ToList();

    private string FreeName(string wanted)
    {
        var taken = new HashSet<string>(_rules.Select(r => FilterNames.Key(r.Name)), StringComparer.Ordinal);
        if (!taken.Contains(FilterNames.Key(wanted)))
        {
            return wanted;
        }

        var suffix = 2;
        while (taken.Contains(FilterNames.Key($"{wanted} ({suffix})")))
        {
            suffix++;
        }

        return $"{wanted} ({suffix})";
    }

    private void Renumber()
    {
        for (var i = 0; i < _rules.Count; i++)
        {
            _rules[i].Order = i;
        }
    }
}
