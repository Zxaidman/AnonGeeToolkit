using System.Collections.ObjectModel;

namespace AnonGee.Core.Filters;

/// <summary>What kind of value Revit's filter-rule factory is handed for one condition.</summary>
public enum RuleValueKind
{
    /// <summary>The operator takes no value ("is empty").</summary>
    None,

    /// <summary>Text, compared case-insensitively.</summary>
    Text,

    /// <summary>A number in Revit's internal units.</summary>
    Number,
}

/// <summary>The value a condition hands to Revit's filter-rule factory.</summary>
/// <param name="Kind">Text, number or none.</param>
/// <param name="Text">The text when <paramref name="Kind"/> is Text.</param>
/// <param name="Number">The internal-unit number when <paramref name="Kind"/> is Number.</param>
public readonly record struct RuleValue(RuleValueKind Kind, string Text, double Number);

/// <summary>
/// Whether a rule can become a real Revit view filter, and what of it (FEAT-13).
/// </summary>
/// <remarks>
/// Ported from <c>lib/anongee_filterrules/filters.py</c>. Everything that decides lives here;
/// the Revit half only builds. This is the one action in the tool that writes to the project:
/// the filter appears in Manage &gt; Filters, survives a save and prints, so it is never
/// automatic and the window asks first. A rule is refused rather than half-converted when it
/// uses a parameter Revit will not filter on, uses "between" (Revit has none; it is two rules
/// joined by AND and silently splitting it would make the filter say something the rule does
/// not), or has no categories. A family or type narrowing converts: Revit exposes Family Name
/// and Type Name as filterable parameters, so the narrowing becomes two more conditions.
/// </remarks>
public static class ViewFilterPlan
{
    /// <summary>The parameter that carries a family narrowing.</summary>
    public const string FamilyParameter = "Family Name";

    /// <summary>The parameter that carries a type narrowing.</summary>
    public const string TypeParameter = "Type Name";

    /// <summary>
    /// What a created filter is called before the rule's name when nobody has said otherwise.
    /// A default, not a rule: which prefix is the team's business.
    /// </summary>
    public const string DefaultPrefix = "AnonGee - ";

    /// <summary>Operator key to the <c>ParameterFilterRuleFactory</c> method that makes it.</summary>
    public static ReadOnlyDictionary<string, string> Factory { get; } = new(new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["equals"] = "CreateEqualsRule",
        ["not_equals"] = "CreateNotEqualsRule",
        ["contains"] = "CreateContainsRule",
        ["not_contains"] = "CreateNotContainsRule",
        ["begins_with"] = "CreateBeginsWithRule",
        ["ends_with"] = "CreateEndsWithRule",
        ["greater"] = "CreateGreaterRule",
        ["greater_equal"] = "CreateGreaterOrEqualRule",
        ["less"] = "CreateLessRule",
        ["less_equal"] = "CreateLessOrEqualRule",
        ["is_empty"] = "CreateHasNoValueParameterRule",
        ["is_not_empty"] = "CreateHasValueParameterRule",
    });

    /// <summary>
    /// Operators this tool has and Revit's filters do not. Listed rather than inferred from the
    /// factory's gaps, so a typo there reads as a missing mapping, not a deliberate exclusion.
    /// </summary>
    public static ReadOnlyCollection<string> Unsupported { get; } = new(["between"]);

    /// <summary>
    /// <paramref name="rule"/> with its family and type narrowing turned into Family Name and
    /// Type Name conditions, put first so the filter reads like the cascade. Returned unchanged
    /// when there is nothing to move.
    /// </summary>
    public static FilterRule Expand(FilterRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        if (rule.Family is null && rule.TypeName is null)
        {
            return rule;
        }

        var added = new List<FilterCondition>();
        if (rule.Family is not null)
        {
            added.Add(new FilterCondition(FamilyParameter, "equals", rule.Family));
        }

        if (rule.TypeName is not null)
        {
            added.Add(new FilterCondition(TypeParameter, "equals", rule.TypeName));
        }

        var grown = rule.Clone();
        grown.Family = null;
        grown.TypeName = null;
        grown.Conditions = [.. added, .. rule.Conditions];
        return grown;
    }

    /// <summary>
    /// Every reason <paramref name="rule"/> cannot become a view filter (empty when it can).
    /// <paramref name="filterable"/> is the parameter names Revit will filter on for the rule's
    /// categories; null skips that check. All reasons are collected, not the first.
    /// </summary>
    public static IReadOnlyList<string> Refusals(FilterRule rule, IEnumerable<string>? filterable = null)
    {
        var reasons = new List<string>();
        rule = Expand(rule);
        if (rule.Categories.Count == 0)
        {
            reasons.Add("a Revit view filter is defined over categories, and this rule has none");
        }

        var known = filterable?.Select(FilterNames.Key).ToHashSet(StringComparer.Ordinal);
        foreach (var condition in rule.Conditions)
        {
            var label = FilterValues.OperatorLabel(condition.Operator) is { Length: > 0 } l ? l : condition.Operator;
            if (Unsupported.Contains(condition.Operator))
            {
                reasons.Add($"Revit has no {PyText.Repr(label)} filter rule; it is two rules joined by AND, "
                    + "and splitting one condition in two would make the filter say something the rule does not");
                continue;
            }

            if (!Factory.ContainsKey(condition.Operator))
            {
                reasons.Add($"{PyText.Repr(label)} has no Revit filter rule behind it");
                continue;
            }

            if (known is not null && !known.Contains(FilterNames.Key(condition.Parameter)))
            {
                reasons.Add(condition.Parameter is FamilyParameter or TypeParameter
                    ? $"this project will not filter on {PyText.Repr(condition.Parameter)} for these categories, so the family "
                      + "and type narrowing cannot be carried over. Remove it, or put the narrowing in as conditions Revit does offer"
                    : $"Revit will not filter on {PyText.Repr(condition.Parameter)} -- it is the \"(no view filter)\" mark in the "
                      + "parameter list. The rule still works here, because pressing it isolates rather than filtering");
            }
        }

        return reasons;
    }

    /// <summary>
    /// What Revit's rule factory should be handed for <paramref name="condition"/>. A decision,
    /// not a Revit call: whether a typed value is a number, and what it is in internal units
    /// ("100 m2" arriving as 100 square feet looks like the filter matching the wrong things).
    /// </summary>
    /// <exception cref="FormatException">The value cannot be read in its unit.</exception>
    public static RuleValue ValueFor(FilterCondition condition)
    {
        ArgumentNullException.ThrowIfNull(condition);
        if (FilterValues.IsValueless(condition.Operator))
        {
            return new RuleValue(RuleValueKind.None, string.Empty, 0);
        }

        // Expected() is the ONE place a value is turned into what Revit stores; deriving it
        // again here is how the two drift.
        var expected = condition.Expected();
        switch (expected)
        {
            case bool b:
                return new RuleValue(RuleValueKind.Text, b ? "yes" : "no", 0);
            case double d:
                return new RuleValue(RuleValueKind.Number, string.Empty, d);
            case long l:
                return new RuleValue(RuleValueKind.Number, string.Empty, l);
        }

        return FilterValues.ParseNumber(expected) is { } parsed
            ? new RuleValue(RuleValueKind.Number, string.Empty, parsed.Number)
            : new RuleValue(RuleValueKind.Text, PyText.Str(expected), 0);
    }

    /// <summary>The created filter's name: <paramref name="prefix"/> (default <see cref="DefaultPrefix"/>; "" for none) plus the rule name.</summary>
    public static string FilterName(FilterRule rule, string? prefix = null)
    {
        ArgumentNullException.ThrowIfNull(rule);
        return (prefix ?? DefaultPrefix) + PlainName(rule);
    }

    /// <summary>
    /// The prefix implied by <paramref name="chosen"/> being the filter name for <paramref name="rule"/>,
    /// or null when the typed name does not end with the rule's name (they renamed this one
    /// filter rather than changing a convention, and guessing would make every later name wrong).
    /// </summary>
    public static string? PrefixOf(string? chosen, FilterRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        var plain = PlainName(rule);
        var typed = (chosen ?? string.Empty).Trim();
        return plain.Length == 0 || !typed.EndsWith(plain, StringComparison.Ordinal) ? null : typed[..^plain.Length];
    }

    /// <summary>The lines the confirmation shows before anything is created: name, categories, every condition.</summary>
    public static IReadOnlyList<string> Plan(FilterRule rule, string? prefix = null)
    {
        rule = Expand(rule);
        var lines = new List<string>
        {
            $"Name: {FilterName(rule, prefix)}",
            $"Categories: {(rule.Categories.Count > 0 ? string.Join(", ", rule.Categories.OrderBy(c => c, StringComparer.Ordinal)) : "(none)")}",
        };
        if (rule.Conditions.Count == 0)
        {
            lines.Add("Rules: none -- it will match everything in those categories");
            return lines;
        }

        lines.Add($"Rules ({(rule.Match == MatchMode.All ? "ALL of" : "ANY of")}):");
        foreach (var c in rule.Conditions)
        {
            var label = FilterValues.OperatorLabel(c.Operator) is { Length: > 0 } l ? l : c.Operator;
            lines.Add(FilterValues.IsValueless(c.Operator)
                ? $"    {c.Parameter} {label}"
                : $"    {c.Parameter} {label} {PyText.Str(c.Value)}{(c.Unit.Length > 0 ? " " + c.Unit : string.Empty)}");
        }

        return lines;
    }

    private static string PlainName(FilterRule rule) => rule.Name.Trim() is { Length: > 0 } n ? n : "unnamed rule";
}

/// <summary>"The model holds more of these than the view shows", explained.</summary>
public static class MatchGap
{
    /// <summary>
    /// The sentence for a view showing fewer matches than the model holds, or "" when there is
    /// nothing to say (or the model count was not measured).
    /// </summary>
    /// <remarks>
    /// A collector scoped to a view returns only what the view already shows, so anything the
    /// view hides is invisible to the tool too. The rule did not fail and the count is not wrong;
    /// it answers a narrower question, and every cause listed is something the user can check.
    /// </remarks>
    public static string Describe(int? inView, int? inModel)
    {
        if (inView is not { } shown || inModel is not { } total || total - shown <= 0)
        {
            return string.Empty;
        }

        return $"{total - shown} more element(s) match this rule in the model than this view can show it ({shown} of {total}). "
            + "Revit hides them from this tool the same way it hides them from you, so the isolate cannot bring them back. "
            + "Check, in this order: Hide in view on the elements themselves, the category in Visibility/Graphics, a view filter "
            + "already on the view, the view range or the crop, a design option, and a closed workset.";
    }

    /// <summary>"18 matched", or "18 matched, 24 in the model" when the view hides some.</summary>
    public static string CountLabel(int count, int? inModel, string verb) =>
        Describe(count, inModel).Length == 0 ? $"{count} {verb}" : $"{count} {verb}, {inModel} in the model";
}
