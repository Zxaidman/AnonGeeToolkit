namespace AnonGee.Core.Bulk;

/// <summary>
/// One rule of a rule-based Bulk tool: when every condition holds, the element gets <see cref="Target"/>.
/// </summary>
/// <typeparam name="TTarget">What the rule assigns: a workset name, a view template id...</typeparam>
/// <param name="Conditions">All must match; none means "every element".</param>
/// <param name="Target">What matching elements get.</param>
/// <param name="TargetName">The target as the user sees it, for the preview.</param>
public sealed record BulkRule<TTarget>(IReadOnlyList<ElementCondition> Conditions, TTarget Target, string TargetName)
{
    /// <summary>True when every condition matches.</summary>
    public bool Matches(ElementFacts facts) => Conditions.All(c => c.Matches(facts));

    /// <summary>"Category is Walls and Level is L1 → Structure".</summary>
    public string Describe() =>
        (Conditions.Count == 0 ? "Every element" : string.Join(" and ", Conditions.Select(c => c.Describe())))
        + " → " + TargetName;
}

/// <summary>An assignment a rule set made.</summary>
/// <typeparam name="TTarget">What was assigned.</typeparam>
/// <param name="Facts">The element.</param>
/// <param name="Rule">The first rule that matched.</param>
/// <param name="RuleIndex">Its position, 0-based.</param>
public sealed record RuleMatch<TTarget>(ElementFacts Facts, BulkRule<TTarget> Rule, int RuleIndex);

/// <summary>Ordered rules; the first rule that matches an element wins, like a firewall table.</summary>
/// <remarks>
/// First-match-wins was chosen over "last wins" or merging because the user can read the cards
/// top to bottom and know the outcome; a catch-all rule goes last.
/// </remarks>
public static class RuleSet
{
    /// <summary>For each element, the first rule that matches it; elements no rule matches are left out.</summary>
    public static IReadOnlyList<RuleMatch<TTarget>> Match<TTarget>(IEnumerable<ElementFacts> elements, IReadOnlyList<BulkRule<TTarget>> rules)
    {
        ArgumentNullException.ThrowIfNull(elements);
        ArgumentNullException.ThrowIfNull(rules);
        var result = new List<RuleMatch<TTarget>>();
        foreach (var facts in elements)
        {
            for (var i = 0; i < rules.Count; i++)
            {
                if (rules[i].Matches(facts))
                {
                    result.Add(new RuleMatch<TTarget>(facts, rules[i], i));
                    break;
                }
            }
        }

        return result;
    }

    /// <summary>
    /// Preview rows for an assignment: Change when the current value differs from the rule's
    /// target, Unchanged when it is already there. <paramref name="current"/> reads the value now.
    /// </summary>
    public static IReadOnlyList<PreviewRow> Preview<TTarget>(IEnumerable<RuleMatch<TTarget>> matches, Func<ElementFacts, string> current)
    {
        ArgumentNullException.ThrowIfNull(matches);
        ArgumentNullException.ThrowIfNull(current);
        return matches.Select(m =>
        {
            var before = current(m.Facts);
            var same = string.Equals(before, m.Rule.TargetName, StringComparison.OrdinalIgnoreCase);
            return new PreviewRow(m.Facts.Id, m.Facts.Name, before, m.Rule.TargetName,
                same ? ChangeState.Unchanged : ChangeState.Change, $"Rule {m.RuleIndex + 1}");
        }).ToList();
    }
}
