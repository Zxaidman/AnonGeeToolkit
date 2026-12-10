namespace AnonGee.Core.Filters;

/// <summary>One parameter test inside a rule: "Area is greater than 100 m2".</summary>
/// <remarks>
/// Ported from <c>Condition</c> in <c>lib/anongee_filterrules/rules.py</c>.
/// <see cref="Value"/> is what the user typed, in <see cref="Unit"/>: a string, a number, or a
/// two-item list for "between". It is converted into Revit's internal unit at compare time,
/// never at save time; storing the converted number would lose which unit the rule was written
/// in, and that cannot be recovered afterwards.
/// </remarks>
public sealed class FilterCondition
{
    /// <summary>Creates a condition. Text is trimmed; an empty operator becomes "equals".</summary>
    public FilterCondition(string? parameter = null, string? op = null, object? value = null, string? unit = null, bool filterable = true)
    {
        Parameter = Clean(parameter);

        // Kept as given even when unknown, so Problems() can name it. Matches() answers false
        // for anything it cannot evaluate; a typo in a hand-edited file that silently became
        // "equals" would be a rule quietly meaning something else.
        Operator = Clean(op) is { Length: > 0 } given ? given : "equals";
        Value = value;
        Unit = Clean(unit);
        Filterable = filterable;
    }

    /// <summary>The parameter name, as Revit shows it.</summary>
    public string Parameter { get; }

    /// <summary>Operator key (see <see cref="FilterValues.Operators"/>).</summary>
    public string Operator { get; }

    /// <summary>What the user typed: string, number, a two-item list for "between", or null.</summary>
    public object? Value { get; }

    /// <summary>Unit token the value was typed in, or "".</summary>
    public string Unit { get; }

    /// <summary>
    /// Whether Revit would accept this parameter in a native view filter. Pressing a rule
    /// isolates, so nothing depends on it; it is carried because it is honest about what Revit
    /// can do with the rule.
    /// </summary>
    public bool Filterable { get; }

    /// <summary>
    /// The value in Revit's internal unit, ready for <see cref="FilterValues.Compare"/>.
    /// </summary>
    /// <exception cref="FormatException">The value cannot be read in its unit.</exception>
    public object? Expected()
    {
        if (FilterValues.IsValueless(Operator))
        {
            return null;
        }

        if (Operator == "between")
        {
            if (Value is not IReadOnlyList<object?> { Count: 2 } pair)
            {
                throw new FormatException("'between' needs two numbers");
            }

            return new object?[] { FilterValues.ToInternal(pair[0], Unit), FilterValues.ToInternal(pair[1], Unit) };
        }

        if (Unit.Length > 0 && Value is double or long or int)
        {
            return FilterValues.ToInternal(Value, Unit);
        }

        if (Unit.Length > 0)
        {
            var parsed = FilterValues.ParseNumber(Value) ?? throw new FormatException($"not a number: {PyText.Repr(Value)}");
            return FilterValues.ToInternal(parsed.Number, Unit);
        }

        return Value;
    }

    /// <summary>Whether <paramref name="actual"/>, straight off the element, satisfies this. Never throws.</summary>
    public bool Matches(object? actual)
    {
        try
        {
            return FilterValues.Compare(actual, Operator, Expected());
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>Sentences for a human. Empty means the condition is usable.</summary>
    public IReadOnlyList<string> Problems()
    {
        var found = new List<string>();
        var who = Parameter.Length > 0 ? Parameter : "a parameter";
        if (Parameter.Length == 0)
        {
            found.Add("a condition has no parameter");
        }

        if (!FilterValues.IsOperator(Operator))
        {
            found.Add($"{PyText.Repr(Operator)} is not an operator this build knows");
            return found;
        }

        if (!FilterValues.IsKnownUnit(Unit))
        {
            found.Add($"{PyText.Repr(Unit)} is not a unit this build knows");
        }

        if (FilterValues.IsValueless(Operator))
        {
            return found;
        }

        if (Operator == "between")
        {
            if (Value is not IReadOnlyList<object?> { Count: 2 } pair || pair.Any(p => FilterValues.ParseNumber(p) is null))
            {
                found.Add($"'{who} is between' needs two numbers");
            }
        }
        else if (FilterValues.IsNumeric(Operator))
        {
            if (FilterValues.ParseNumber(Value) is null)
            {
                found.Add($"'{who} {FilterValues.OperatorLabel(Operator)}' needs a number, not {PyText.Repr(Value)}");
            }
        }
        else if (Value is null || PyText.Str(Value).Trim().Length == 0)
        {
            found.Add($"'{who} {FilterValues.OperatorLabel(Operator)}' has no value");
        }

        return found;
    }

    /// <summary>A copy with <paramref name="parameter"/> in place of this one's (for family/type expansion).</summary>
    public FilterCondition With(string? parameter = null, string? op = null, object? value = null) =>
        new(parameter ?? Parameter, op ?? Operator, value ?? Value, Unit, Filterable);

    private static string Clean(string? text) => text?.Trim() ?? string.Empty;
}
