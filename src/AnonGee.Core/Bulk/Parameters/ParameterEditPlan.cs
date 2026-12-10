using System.Globalization;
using AnonGee.Core.Filters.Parameters;

namespace AnonGee.Core.Bulk.Parameters;

/// <summary>The operations of Bulk Parameter Edit.</summary>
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

    /// <summary>Clear the value.</summary>
    Clear,

    /// <summary>Copy the value of another parameter of the same element.</summary>
    CopyFrom,

    /// <summary>Number × factor + offset, keeping the value's units.</summary>
    Calculate,
}

/// <summary>What Bulk Parameter Edit does to the chosen parameter.</summary>
public sealed record ParameterEditRule
{
    /// <summary>The operation.</summary>
    public ParameterOperation Operation { get; init; } = ParameterOperation.Set;

    /// <summary>Set: the value. Prefix/Suffix: the text. FindReplace: the text to find.</summary>
    public string Value { get; init; } = string.Empty;

    /// <summary>FindReplace: the replacement.</summary>
    public string Replacement { get; init; } = string.Empty;

    /// <summary>CopyFrom: the parameter to copy from.</summary>
    public string SourceParameter { get; init; } = string.Empty;

    /// <summary>Calculate: multiplier.</summary>
    public double Factor { get; init; } = 1;

    /// <summary>Calculate: added after multiplying, in the value's own units.</summary>
    public double Offset { get; init; }

    /// <summary>Calculate: decimals kept.</summary>
    public int Decimals { get; init; } = 2;

    /// <summary>Why the rule cannot run yet, or null.</summary>
    public string? Error => Operation switch
    {
        ParameterOperation.FindReplace when Value.Length == 0 => "Type the text to find.",
        ParameterOperation.CopyFrom when SourceParameter.Length == 0 => "Pick the parameter to copy from.",
        ParameterOperation.Calculate when Factor == 1 && Offset == 0 => "Set a factor or an offset.",
        ParameterOperation.Calculate when Decimals is < 0 or > 6 => "Decimals must be between 0 and 6.",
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
/// <param name="Source">CopyFrom: the source parameter's display value; null when the element lacks it.</param>
public sealed record ParameterTarget(long Id, string Name, ParameterStorage Storage, string Display, string Text, bool IsReadOnly, string? Source = null);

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

    /// <summary>Every target, for the preview.</summary>
    public IReadOnlyList<PreviewRow> Rows { get; }

    /// <summary>Builds the plan for <paramref name="targets"/>.</summary>
    /// <exception cref="ArgumentException">The rule is incomplete (<see cref="ParameterEditRule.Error"/>).</exception>
    public static ParameterEditPlan Create(IEnumerable<ParameterTarget> targets, ParameterEditRule rule)
    {
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(rule);
        if (rule.Error is { } error)
        {
            throw new ArgumentException(error, nameof(rule));
        }

        var steps = new List<ParameterStep>();
        var rows = new List<PreviewRow>();
        foreach (var t in targets)
        {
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

            var (write, after) = Plan(t, rule);
            if (write.Kind == ParameterWriteKind.Refused)
            {
                rows.Add(Row(t, t.Display, ChangeState.Skip, write.Error));
            }
            else if (string.Equals(after, t.Display, StringComparison.Ordinal))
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

    private static PreviewRow Row(ParameterTarget t, string after, ChangeState state, string note = "") =>
        new(t.Id, t.Name, t.Display, after, state, note);

    private static (ParameterWrite Write, string After) Plan(ParameterTarget t, ParameterEditRule rule)
    {
        switch (rule.Operation)
        {
            case ParameterOperation.Set:
                return (ParameterEdit.Plan(t.Storage, t.Text, ParameterEdit.Set, rule.Value, null), rule.Value);
            case ParameterOperation.Prefix:
                return (ParameterEdit.Plan(t.Storage, t.Text, ParameterEdit.Prefix, rule.Value, null), rule.Value + t.Text);
            case ParameterOperation.Suffix:
                return (ParameterEdit.Plan(t.Storage, t.Text, ParameterEdit.Suffix, rule.Value, null), t.Text + rule.Value);
            case ParameterOperation.FindReplace:
                return (ParameterEdit.Plan(t.Storage, t.Text, ParameterEdit.Replace, rule.Value, rule.Replacement),
                    ParameterEdit.Preview(t.Text, ParameterEdit.Replace, rule.Value, rule.Replacement));
            case ParameterOperation.Clear:
                return (ParameterEdit.Plan(t.Storage, t.Text, ParameterEdit.Delete, null, null), string.Empty);
            case ParameterOperation.CopyFrom:
                if (t.Source is null)
                {
                    return (ParameterWrite.Refuse($"No parameter \"{rule.SourceParameter}\""), t.Display);
                }

                if (t.Storage == ParameterStorage.Reference)
                {
                    return (ParameterWrite.Refuse("Copying into an element parameter is not supported"), t.Display);
                }

                return (ParameterEdit.Plan(t.Storage, t.Text, ParameterEdit.Set, t.Source, null), t.Source);
            case ParameterOperation.Calculate:
                return Calculate(t, rule);
            default:
                return (ParameterWrite.Refuse("Unknown operation"), t.Display);
        }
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

        var decimals = t.Storage == ParameterStorage.Whole && unit.Length == 0 ? 0 : rule.Decimals;
        var result = Math.Round((number * rule.Factor) + rule.Offset, decimals, MidpointRounding.AwayFromZero);
        var text = result.ToString("0." + new string('#', Math.Max(decimals, 0)), CultureInfo.CurrentCulture).TrimEnd('.') + unit;
        var write = new ParameterWrite(ParameterWriteKind.ValueString, text,
            Whole: t.Storage == ParameterStorage.Whole && unit.Length == 0 ? (long)result : null);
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
