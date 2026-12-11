using System.Globalization;
using AnonGee.Core.Filters.Parameters;

namespace AnonGee.Core.Bulk.Parameters;

/// <summary>The operations of Bulk Parameter Edit.</summary>
/// <remarks>Saved nowhere, so values may be reordered; keep the window's tag order in step.</remarks>
public enum ParameterOperation
{
    /// <summary>Set a new value (text, number with units, yes/no, "[id] name").</summary>
    Set,

    /// <summary>Put text in front of a text value.</summary>
    Prefix,

    /// <summary>Put text after a text value.</summary>
    Suffix,

    /// <summary>Replace text inside a text value.</summary>
    FindReplace,

    /// <summary>Change the case of a text value.</summary>
    Case,

    /// <summary>Clear the value.</summary>
    Clear,

    /// <summary>Number × factor + offset, keeping the value's units.</summary>
    Calculate,

    /// <summary>Build the value from other parameters: <c>{Mark}-{Level}</c>, or <c>{Width} * 2</c> for a number.</summary>
    Formula,

    /// <summary>Number the elements in list order from a start value: D-01, D-02...</summary>
    Sequence,
}

/// <summary>What Bulk Parameter Edit does to the chosen parameter.</summary>
public sealed record ParameterEditRule
{
    /// <summary>The operation.</summary>
    public ParameterOperation Operation { get; init; } = ParameterOperation.Set;

    /// <summary>
    /// Set: the value. Prefix/Suffix: the text. FindReplace: the text to find. Formula: the
    /// formula. Sequence: the first value.
    /// </summary>
    public string Value { get; init; } = string.Empty;

    /// <summary>FindReplace: the replacement.</summary>
    public string Replacement { get; init; } = string.Empty;

    /// <summary>Case: the case to change to.</summary>
    public TextCase Case { get; init; } = TextCase.Upper;

    /// <summary>Calculate: multiplier.</summary>
    public double Factor { get; init; } = 1;

    /// <summary>Calculate: added after multiplying, in the value's own units.</summary>
    public double Offset { get; init; }

    /// <summary>Calculate and number Formula: decimals kept.</summary>
    public int Decimals { get; init; } = 2;

    /// <summary>Sequence: added for each next element.</summary>
    public long Step { get; init; } = 1;

    /// <summary>The parameters the rule reads besides the edited one (Formula tokens).</summary>
    public IReadOnlyList<string> Reads => Operation == ParameterOperation.Formula ? ParameterFormula.Variables(Value) : [];

    /// <summary>Why the rule cannot run yet, or null.</summary>
    public string? Error => Operation switch
    {
        ParameterOperation.FindReplace when Value.Length == 0 => "Type the text to find.",
        ParameterOperation.Formula when Value.Trim().Length == 0 => "Type a formula, such as {Mark}-{Level}.",
        ParameterOperation.Sequence when Value.Trim().Length == 0 => "Type the first value, such as D-01.",
        ParameterOperation.Sequence when Step == 0 => "Step cannot be 0.",
        ParameterOperation.Calculate when Factor == 1 && Offset == 0 => "Set a factor or an offset.",
        ParameterOperation.Calculate or ParameterOperation.Formula when Decimals is < 0 or > 6 => "Decimals must be between 0 and 6.",
        _ => null,
    };
}

/// <summary>One element's copy of the edited parameter, as read from the model.</summary>
/// <param name="Id">Element id.</param>
/// <param name="Name">Element name for the preview.</param>
/// <param name="Storage">How Revit stores the value; None when the element lacks the parameter.</param>
/// <param name="Display">The value as the user sees it ("3000 mm", "Yes", "Level 1").</param>
/// <param name="Text">AsString() for text parameters; the same as <paramref name="Display"/> otherwise.</param>
/// <param name="IsReadOnly">True for read-only or formula-driven values.</param>
/// <param name="Facts">
/// Category, level and the other parameters the rule and the conditions read, by name; null
/// when none were read.
/// </param>
public sealed record ParameterTarget(long Id, string Name, ParameterStorage Storage, string Display, string Text, bool IsReadOnly, ElementFacts? Facts = null)
{
    /// <summary>The value of <paramref name="field"/> (Name, Category, Level or a parameter), or null.</summary>
    public string? Get(string field) => Facts?.Get(field);

    /// <summary>The facts conditions test; an element read without any is matched on its name only.</summary>
    public ElementFacts ConditionFacts => Facts ?? new ElementFacts(Id, Name, string.Empty, string.Empty, new Dictionary<string, string>());
}

/// <summary>One planned write.</summary>
/// <param name="Id">Element id.</param>
/// <param name="Write">What to call on the parameter.</param>
public sealed record ParameterStep(long Id, ParameterWrite Write);

/// <summary>Bulk Parameter Edit's plan: the preview rows and the writes, built from the same rule.</summary>
public sealed class ParameterEditPlan
{
    private ParameterEditPlan(IReadOnlyList<ParameterStep> steps, IReadOnlyList<PreviewRow> rows)
    {
        Steps = steps;
        Rows = rows;
    }

    /// <summary>Writes to make.</summary>
    public IReadOnlyList<ParameterStep> Steps { get; }

    /// <summary>Every target that passed the conditions, for the preview.</summary>
    public IReadOnlyList<PreviewRow> Rows { get; }

    /// <summary>The ids of <see cref="Rows"/>: the elements the conditions kept.</summary>
    public IReadOnlyList<long> Matches => Rows.Select(r => r.Id).ToList();

    /// <summary>Builds the plan for <paramref name="targets"/>, in their order.</summary>
    /// <param name="targets">The ticked elements.</param>
    /// <param name="rule">What to do.</param>
    /// <param name="conditions">Only elements that pass are planned; none keeps every element.</param>
    /// <param name="matchAll">True: every condition must pass. False: any one.</param>
    /// <exception cref="ArgumentException">The rule is incomplete (<see cref="ParameterEditRule.Error"/>).</exception>
    public static ParameterEditPlan Create(
        IEnumerable<ParameterTarget> targets,
        ParameterEditRule rule,
        IReadOnlyList<ElementCondition>? conditions = null,
        bool matchAll = true)
    {
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(rule);
        if (rule.Error is { } error)
        {
            throw new ArgumentException(error, nameof(rule));
        }

        conditions ??= [];
        var steps = new List<ParameterStep>();
        var rows = new List<PreviewRow>();
        var sequence = 0L;
        foreach (var t in targets)
        {
            if (conditions.Count > 0 && !Passes(t.ConditionFacts, conditions, matchAll))
            {
                continue;
            }

            if (t.Storage == ParameterStorage.None)
            {
                rows.Add(Row(t, t.Display, ChangeState.Skip, "No such parameter"));
                continue;
            }

            if (t.IsReadOnly)
            {
                rows.Add(Row(t, t.Display, ChangeState.Skip, "Read-only or set by a formula"));
                continue;
            }

            // A sequence numbers only the elements it can write, so it has no gaps.
            var (write, after) = Plan(t, rule, sequence);
            if (write.Kind == ParameterWriteKind.Refused)
            {
                rows.Add(Row(t, t.Display, ChangeState.Skip, write.Error));
                continue;
            }

            if (rule.Operation == ParameterOperation.Sequence)
            {
                sequence++;
            }

            if (string.Equals(after, t.Display, StringComparison.Ordinal))
            {
                rows.Add(Row(t, after, ChangeState.Unchanged));
            }
            else
            {
                rows.Add(Row(t, after, ChangeState.Change));
                steps.Add(new ParameterStep(t.Id, write));
            }
        }

        return new ParameterEditPlan(steps, rows);
    }

    private static bool Passes(ElementFacts facts, IReadOnlyList<ElementCondition> conditions, bool matchAll) =>
        matchAll ? conditions.All(c => c.Matches(facts)) : conditions.Any(c => c.Matches(facts));

    private static PreviewRow Row(ParameterTarget t, string after, ChangeState state, string note = "") =>
        new(t.Id, t.Name, t.Display, after, state, note);

    private static (ParameterWrite Write, string After) Plan(ParameterTarget t, ParameterEditRule rule, long sequence)
    {
        switch (rule.Operation)
        {
            case ParameterOperation.Set:
                return Set(t, rule.Value);
            case ParameterOperation.Prefix:
                return (ParameterEdit.Plan(t.Storage, t.Text, ParameterEdit.Prefix, rule.Value, null), rule.Value + t.Text);
            case ParameterOperation.Suffix:
                return (ParameterEdit.Plan(t.Storage, t.Text, ParameterEdit.Suffix, rule.Value, null), t.Text + rule.Value);
            case ParameterOperation.FindReplace:
                return (ParameterEdit.Plan(t.Storage, t.Text, ParameterEdit.Replace, rule.Value, rule.Replacement),
                    ParameterEdit.Preview(t.Text, ParameterEdit.Replace, rule.Value, rule.Replacement));
            case ParameterOperation.Case:
                if (t.Storage != ParameterStorage.Text)
                {
                    return (ParameterWrite.Refuse("Case works on a text parameter"), t.Display);
                }

                return Set(t, ParameterFormula.ApplyCase(t.Text, rule.Case));
            case ParameterOperation.Clear:
                return (ParameterEdit.Plan(t.Storage, t.Text, ParameterEdit.Delete, null, null), string.Empty);
            case ParameterOperation.Calculate:
                return Calculate(t, rule);
            case ParameterOperation.Formula:
                return Formula(t, rule);
            case ParameterOperation.Sequence:
                return Set(t, ParameterFormula.Sequence(rule.Value.Trim(), sequence, rule.Step));
            default:
                return (ParameterWrite.Refuse("Unknown operation"), t.Display);
        }
    }

    private static (ParameterWrite, string) Set(ParameterTarget t, string value) =>
        (ParameterEdit.Plan(t.Storage, t.Text, ParameterEdit.Set, value, null), value);

    /// <summary>
    /// Text targets get the template filled in; number targets get the arithmetic, written in
    /// the target's own unit like <see cref="Calculate"/>. An element reference takes the text
    /// as "[id] name" or an id, like Set.
    /// </summary>
    private static (ParameterWrite, string) Formula(ParameterTarget t, ParameterEditRule rule)
    {
        string? error;
        if (t.Storage is ParameterStorage.Real or ParameterStorage.Whole)
        {
            var number = ParameterFormula.Number(rule.Value, t.Get, out error);
            if (number is null)
            {
                return (ParameterWrite.Refuse(error ?? "Formula failed"), t.Display);
            }

            var unit = TrySplitNumber(t.Display, out _, out var shown) ? shown : string.Empty;
            return NumberWrite(t, number.Value, rule.Decimals, unit);
        }

        var text = ParameterFormula.Text(rule.Value, t.Get, out error);
        return text is null ? (ParameterWrite.Refuse(error ?? "Formula failed"), t.Display) : Set(t, text);
    }

    /// <summary>
    /// Calculates on the number the user sees and keeps its unit text, so "3000 mm" × 1.1 is
    /// written back as "3300 mm" through Revit's own unit parsing. Working in display units
    /// means the factor and offset mean what the user typed, whatever Revit's internal unit is.
    /// </summary>
    private static (ParameterWrite, string) Calculate(ParameterTarget t, ParameterEditRule rule)
    {
        if (t.Storage is not (ParameterStorage.Real or ParameterStorage.Whole))
        {
            return (ParameterWrite.Refuse("Calculate needs a number parameter"), t.Display);
        }

        if (!TrySplitNumber(t.Display, out var number, out var unit))
        {
            return (ParameterWrite.Refuse($"\"{t.Display}\" is not a number"), t.Display);
        }

        return NumberWrite(t, (number * rule.Factor) + rule.Offset, rule.Decimals, unit);
    }

    /// <summary>
    /// Writes <paramref name="value"/> as text with <paramref name="unit"/> through Revit's own
    /// unit parsing; a plain whole number (no unit) is written as the integer.
    /// </summary>
    private static (ParameterWrite, string) NumberWrite(ParameterTarget t, double value, int decimals, string unit)
    {
        var whole = t.Storage == ParameterStorage.Whole && unit.Length == 0;
        if (whole)
        {
            decimals = 0;
        }

        var result = Math.Round(value, decimals, MidpointRounding.AwayFromZero);
        if (whole && result is > long.MaxValue or < long.MinValue)
        {
            return (ParameterWrite.Refuse("The result is too large"), t.Display);
        }

        var text = result.ToString("0." + new string('#', Math.Max(decimals, 0)), CultureInfo.CurrentCulture).TrimEnd('.') + unit;
        var write = new ParameterWrite(ParameterWriteKind.ValueString, text, Whole: whole ? (long)result : null);
        return (write, text);
    }

    /// <summary>Splits "3 000,5 mm" into 3000.5 and " mm" (current culture, then invariant).</summary>
    public static bool TrySplitNumber(string display, out double number, out string unit)
    {
        number = 0;
        unit = string.Empty;
        if (string.IsNullOrWhiteSpace(display))
        {
            return false;
        }

        var text = display.Trim();
        var end = 0;
        // Digits, signs and separators; a space only when a digit follows (a thousands gap,
        // not the gap before the unit).
        bool NextIsDigit(int i) => i + 1 < text.Length && char.IsDigit(text[i + 1]);
        while (end < text.Length
            && (char.IsDigit(text[end])
                || text[end] is '.' or ',' or '-' or '+'
                || (text[end] is ' ' or '\u00a0' && NextIsDigit(end))))
        {
            end++;
        }

        if (end == 0)
        {
            return false;
        }

        var digits = text[..end].Replace(" ", string.Empty, StringComparison.Ordinal).Replace(" ", string.Empty, StringComparison.Ordinal);
        if (!double.TryParse(digits, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.CurrentCulture, out number)
            && !double.TryParse(digits, NumberStyles.Float, CultureInfo.InvariantCulture, out number))
        {
            return false;
        }

        unit = text[end..];
        return true;
    }
}
