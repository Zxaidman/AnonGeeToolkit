using System.Globalization;

namespace AnonGee.Core.Filters;

/// <summary>How a rule combines its conditions.</summary>
public static class MatchMode
{
    /// <summary>Every condition must be true.</summary>
    public const string All = "all";

    /// <summary>At least one condition must be true.</summary>
    public const string Any = "any";
}

/// <summary>
/// A named, saved narrowing (Category &gt; Family &gt; Type &gt; parameter conditions) and the
/// button it becomes.
/// </summary>
/// <remarks>
/// Ported from <c>Rule</c> in <c>lib/anongee_filterrules/rules.py</c>. Every reference is a
/// string, never an element id: ids do not survive a session, let alone another project. Every
/// level below the category is optional ("all the structural columns" is a rule). A rule with no
/// conditions matches everything in its cascade. <see cref="Source"/> says which store the rule
/// was loaded from and is deliberately not saved: where a rule came from is a fact about the
/// file it was in, and writing it would make a project rule copied to the machine store lie.
/// </remarks>
public sealed class FilterRule
{
    private static int _counter;

    /// <summary>Creates a rule; a missing id is minted.</summary>
    public FilterRule(
        string? name = null,
        IEnumerable<string?>? categories = null,
        string? family = null,
        string? typeName = null,
        string? match = MatchMode.All,
        IEnumerable<FilterCondition>? conditions = null,
        string? id = null,
        int order = 0,
        string source = "")
    {
        Id = string.IsNullOrEmpty(id) ? NewId() : id;
        Name = name?.Trim() ?? string.Empty;
        Order = order;
        Categories = (categories ?? []).Select(c => c?.Trim() ?? string.Empty).Where(c => c.Length > 0).ToList();
        Family = string.IsNullOrWhiteSpace(family) ? null : family.Trim();
        TypeName = string.IsNullOrWhiteSpace(typeName) ? null : typeName.Trim();

        // Unlike an unknown operator, an unknown match mode IS folded to a default: there are
        // only two, every condition stays evaluable either way, and "all" is the narrower reading.
        Match = match is MatchMode.Any ? MatchMode.Any : MatchMode.All;
        Conditions = (conditions ?? []).ToList();
        Source = source ?? string.Empty;
    }

    /// <summary>Stable id; the panel button is drawn from it, so it survives renames and reorders.</summary>
    public string Id { get; set; }

    /// <summary>The button text.</summary>
    public string Name { get; set; }

    /// <summary>Position in the set (the order the panel draws buttons in).</summary>
    public int Order { get; set; }

    /// <summary>Category names the rule looks in.</summary>
    public IReadOnlyList<string> Categories { get; set; }

    /// <summary>Family name, or null for any family.</summary>
    public string? Family { get; set; }

    /// <summary>Type name, or null for any type.</summary>
    public string? TypeName { get; set; }

    /// <summary><see cref="MatchMode.All"/> or <see cref="MatchMode.Any"/>.</summary>
    public string Match { get; set; }

    /// <summary>The parameter conditions, in order.</summary>
    public IReadOnlyList<FilterCondition> Conditions { get; set; }

    /// <summary>Which store the rule came from ("machine", "project", "shared"); not saved.</summary>
    public string Source { get; set; }

    /// <summary>A short, stable, sortable id: the clock plus a counter, so two made in one tick differ.</summary>
    public static string NewId()
    {
        var count = Interlocked.Increment(ref _counter);
        var millis = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        return string.Format(CultureInfo.InvariantCulture, "r-{0:x}-{1:x4}", millis, count % 0xFFFF);
    }

    /// <summary>A deep copy (same id and source).</summary>
    public FilterRule Clone() =>
        new(Name, Categories, Family, TypeName, Match, Conditions, Id, Order, Source);

    /// <summary>
    /// Whether an element whose parameters are <paramref name="parameterValues"/> passes. A
    /// parameter the element does not have is simply absent and its condition does not match.
    /// No conditions means yes.
    /// </summary>
    public bool MatchesValues(IReadOnlyDictionary<string, object?> parameterValues)
    {
        ArgumentNullException.ThrowIfNull(parameterValues);
        if (Conditions.Count == 0)
        {
            return true;
        }

        bool Test(FilterCondition c) => c.Matches(parameterValues.TryGetValue(c.Parameter, out var v) ? v : null);
        return Match == MatchMode.All ? Conditions.All(Test) : Conditions.Any(Test);
    }

    /// <summary>
    /// The parameter names this rule needs read off an element, in order, once each. The Revit
    /// side reads only these: reading every parameter of every element is the difference between
    /// a live count and a frozen window on a real model.
    /// </summary>
    public IReadOnlyList<string> ConditionParameters()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        return Conditions.Select(c => c.Parameter).Where(p => p.Length > 0 && seen.Add(p)).ToList();
    }

    /// <summary>
    /// The cascade below the category against one element's facts. Family and type compare
    /// Revit's way; an empty one on the rule means any. The category is settled by the collector.
    /// </summary>
    public bool MatchesElement(string? family, string? typeName, IReadOnlyDictionary<string, object?>? parameterValues)
    {
        if (Family is not null && !FilterNames.Same(Family, family))
        {
            return false;
        }

        if (TypeName is not null && !FilterNames.Same(TypeName, typeName))
        {
            return false;
        }

        return MatchesValues(parameterValues ?? new Dictionary<string, object?>());
    }

    /// <summary>Whether the rule looks in <paramref name="categoryName"/> (Revit's name rule).</summary>
    public bool WantsCategory(string? categoryName) => Categories.Any(mine => FilterNames.Same(categoryName, mine));

    /// <summary>Sentences for a human. Empty means the rule is usable.</summary>
    public IReadOnlyList<string> Problems()
    {
        var found = new List<string>();
        if (Name.Length == 0)
        {
            found.Add("the rule has no name");
        }

        if (Categories.Count == 0)
        {
            found.Add($"{(Name.Length > 0 ? Name : "a rule")}: no category chosen");
        }

        foreach (var condition in Conditions)
        {
            found.AddRange(condition.Problems());
        }

        return found;
    }

    /// <summary>The cascade as one line, for a tooltip or a list row.</summary>
    public string Summary()
    {
        var parts = new List<string> { Categories.Count > 0 ? string.Join(" + ", Categories) : "no category" };
        if (Family is not null)
        {
            parts.Add(Family);
        }

        if (TypeName is not null)
        {
            parts.Add(TypeName);
        }

        foreach (var c in Conditions)
        {
            var value = FilterValues.IsValueless(c.Operator) ? string.Empty : PyText.Str(c.Value);
            var unit = c.Unit.Length > 0 ? " " + c.Unit : string.Empty;
            parts.Add($"{c.Parameter} {FilterValues.OperatorLabel(c.Operator)} {value}{unit}".Trim());
        }

        return string.Join(" > ", parts);
    }

    /// <summary>
    /// What makes two rules the same rule for display: name, cascade, match mode and every
    /// condition in order. Not id, order or source: two copies of one rule in two stores have
    /// different ids and sources, which is the point.
    /// </summary>
    public string Fingerprint()
    {
        var parts = new List<string>
        {
            FilterNames.Key(Name),
            string.Join("|", Categories.Select(FilterNames.Key).OrderBy(k => k, StringComparer.Ordinal)),
            FilterNames.Key(Family ?? string.Empty),
            FilterNames.Key(TypeName ?? string.Empty),
            Match,
        };
        parts.AddRange(Conditions.Select(c => $"{FilterNames.Key(c.Parameter)}\u001f{c.Operator}\u001f{PyText.Str(c.Value)}\u001f{c.Unit}"));
        return string.Join("\u001e", parts);
    }
}

/// <summary>
/// One element reduced to the plain facts a rule is decided on: an id, two names, and only the
/// parameters the rule asked for. It is what crosses from Revit's thread to the window.
/// </summary>
/// <param name="Id">Element id value.</param>
/// <param name="Family">Family name, or null.</param>
/// <param name="TypeName">Type name, or null.</param>
/// <param name="Values">Parameter name to value (null, bool, long, double or string).</param>
public sealed record ElementRow(long Id, string? Family, string? TypeName, IReadOnlyDictionary<string, object?> Values)
{
    /// <summary>Whether <paramref name="rule"/> matches this element.</summary>
    public bool Matches(FilterRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        return rule.MatchesElement(Family, TypeName, Values);
    }

    /// <summary>The ids of the <paramref name="rows"/> that <paramref name="rule"/> matches, in the order given.</summary>
    public static IReadOnlyList<long> Select(IEnumerable<ElementRow> rows, FilterRule rule)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return rows.Where(r => r.Matches(rule)).Select(r => r.Id).ToList();
    }
}
