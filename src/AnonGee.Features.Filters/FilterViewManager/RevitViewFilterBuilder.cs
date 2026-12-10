using AnonGee.Core.Filters;
using Autodesk.Revit.DB;
using FilterRule = AnonGee.Core.Filters.FilterRule;
using RevitRule = Autodesk.Revit.DB.FilterRule;

namespace AnonGee.Features.Filters.FilterViewManager;

/// <summary>
/// Turns a rule into a real Revit view filter (Manage &gt; Filters): the one thing in Filter
/// View Manager that writes to the project. Revit thread only.
/// </summary>
public static class RevitViewFilterBuilder
{
    /// <summary>The transaction name.</summary>
    public const string TransactionName = "AnonGee · Filter View Manager (create view filter)";

    // Revit compares doubles within a tolerance; this one is far below any unit anyone types.
    private const double Epsilon = 1e-9;

    /// <summary>
    /// Creates the filter named <paramref name="name"/>. An existing filter of that name is
    /// never overwritten: the user is told, and chooses.
    /// </summary>
    /// <returns>The new filter's id (0 when none) and why not.</returns>
    public static (long Id, string Why) Create(Document doc, FilterRule rule, string name)
    {
        ArgumentNullException.ThrowIfNull(doc);
        ArgumentNullException.ThrowIfNull(rule);
        if (Existing(doc, name))
        {
            return (0, $"'{name}' already exists in Manage > Filters. Rename the rule, or delete that filter first.");
        }

        var (filter, ids, why) = Build(doc, rule);
        if (why.Length > 0 || ids is null)
        {
            return (0, why);
        }

        using var transaction = new Transaction(doc, TransactionName);
        try
        {
            transaction.Start();
            var made = ParameterFilterElement.Create(doc, name, ids);
            if (filter is not null)
            {
                made.SetElementFilter(filter);
            }

            transaction.Commit();
            return (made.Id.Value, string.Empty);
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            if (transaction.HasStarted() && !transaction.HasEnded())
            {
                transaction.RollBack();
            }

            return (0, $"Revit refused to create the filter: {ex.Message}");
        }
    }

    private static (ElementFilter? Filter, List<ElementId>? Ids, string Why) Build(Document doc, FilterRule rule)
    {
        var byKey = new Dictionary<string, ElementId>(StringComparer.Ordinal);
        foreach (Category category in doc.Settings.Categories)
        {
            byKey.TryAdd(FilterNames.Key(category.Name), category.Id);
        }

        var missing = rule.Categories.Where(c => !byKey.ContainsKey(FilterNames.Key(c))).ToList();
        if (missing.Count > 0)
        {
            return (null, null, $"this project has no category called {string.Join(", ", missing.Select(m => $"'{m}'"))}");
        }

        var ids = rule.Categories.Select(c => byKey[FilterNames.Key(c)]).Distinct().ToList();
        if (ids.Count == 0)
        {
            return (null, null, "the rule names no categories this project has");
        }

        var refusals = ViewFilterPlan.Refusals(rule, RevitRuleQuery.FilterableNames(doc, ids));
        if (refusals.Count > 0)
        {
            return (null, null, string.Join("; ", refusals));
        }

        var expanded = ViewFilterPlan.Expand(rule);
        var built = new List<ElementFilter>();
        foreach (var condition in expanded.Conditions)
        {
            var (made, why) = RuleFor(doc, ids, condition);
            if (made is null)
            {
                return (null, null, why);
            }

            built.Add(new ElementParameterFilter(made));
        }

        if (built.Count == 0)
        {
            return (null, ids, string.Empty);
        }

        var combined = built[0];
        foreach (var extra in built.Skip(1))
        {
            combined = expanded.Match == MatchMode.All ? new LogicalAndFilter(combined, extra) : new LogicalOrFilter(combined, extra);
        }

        return (combined, ids, string.Empty);
    }

    private static (RevitRule? Rule, string Why) RuleFor(Document doc, List<ElementId> categoryIds, FilterCondition condition)
    {
        var parameterId = ParameterFilterUtilities.GetFilterableParametersInCommon(doc, categoryIds)
            .FirstOrDefault(id => FilterNames.Same(RevitRuleQuery.NameOfParameter(doc, id), condition.Parameter));
        if (parameterId is null)
        {
            return (null, $"Revit will not filter on '{condition.Parameter}' for these categories");
        }

        if (!ViewFilterPlan.Factory.TryGetValue(condition.Operator, out var method))
        {
            return (null, $"'{condition.Operator}' has no Revit filter rule");
        }

        RuleValue value;
        try
        {
            value = ViewFilterPlan.ValueFor(condition);
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException)
        {
            return (null, $"could not read the value for '{condition.Parameter}': {ex.Message}");
        }

        try
        {
            return (Make(method, parameterId, value), string.Empty);
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            return (null, $"Revit refused '{condition.Parameter}': {ex.Message}");
        }
    }

    // One ParameterFilterRuleFactory call per operator. Text rules are case-insensitive, as
    // the rule's own matching is. The text-only rules (contains, begins / ends with) take a
    // number as its text.
    private static RevitRule Make(string method, ElementId parameter, RuleValue value)
    {
        var text = value.Kind == RuleValueKind.Number ? value.Number.ToString("R", System.Globalization.CultureInfo.InvariantCulture) : value.Text;
        var number = value.Kind == RuleValueKind.Number;
        return method switch
        {
            "CreateHasNoValueParameterRule" => ParameterFilterRuleFactory.CreateHasNoValueParameterRule(parameter),
            "CreateHasValueParameterRule" => ParameterFilterRuleFactory.CreateHasValueParameterRule(parameter),
            "CreateEqualsRule" when number => ParameterFilterRuleFactory.CreateEqualsRule(parameter, value.Number, Epsilon),
            "CreateEqualsRule" => ParameterFilterRuleFactory.CreateEqualsRule(parameter, text),
            "CreateNotEqualsRule" when number => ParameterFilterRuleFactory.CreateNotEqualsRule(parameter, value.Number, Epsilon),
            "CreateNotEqualsRule" => ParameterFilterRuleFactory.CreateNotEqualsRule(parameter, text),
            "CreateGreaterRule" when number => ParameterFilterRuleFactory.CreateGreaterRule(parameter, value.Number, Epsilon),
            "CreateGreaterRule" => ParameterFilterRuleFactory.CreateGreaterRule(parameter, text),
            "CreateGreaterOrEqualRule" when number => ParameterFilterRuleFactory.CreateGreaterOrEqualRule(parameter, value.Number, Epsilon),
            "CreateGreaterOrEqualRule" => ParameterFilterRuleFactory.CreateGreaterOrEqualRule(parameter, text),
            "CreateLessRule" when number => ParameterFilterRuleFactory.CreateLessRule(parameter, value.Number, Epsilon),
            "CreateLessRule" => ParameterFilterRuleFactory.CreateLessRule(parameter, text),
            "CreateLessOrEqualRule" when number => ParameterFilterRuleFactory.CreateLessOrEqualRule(parameter, value.Number, Epsilon),
            "CreateLessOrEqualRule" => ParameterFilterRuleFactory.CreateLessOrEqualRule(parameter, text),
            "CreateContainsRule" => ParameterFilterRuleFactory.CreateContainsRule(parameter, text),
            "CreateNotContainsRule" => ParameterFilterRuleFactory.CreateNotContainsRule(parameter, text),
            "CreateBeginsWithRule" => ParameterFilterRuleFactory.CreateBeginsWithRule(parameter, text),
            "CreateEndsWithRule" => ParameterFilterRuleFactory.CreateEndsWithRule(parameter, text),
            _ => throw new ArgumentException($"no Revit filter rule called {method}", nameof(method)),
        };
    }

    private static bool Existing(Document doc, string name)
    {
        using var collector = new FilteredElementCollector(doc).OfClass(typeof(ParameterFilterElement));
        return collector.Any(e => FilterNames.Same(e.Name, name));
    }
}
