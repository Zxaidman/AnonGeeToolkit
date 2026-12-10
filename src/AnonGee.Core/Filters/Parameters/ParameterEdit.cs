using System.Collections.ObjectModel;
using System.Globalization;

namespace AnonGee.Core.Filters.Parameters;

/// <summary>One edit row of One/Multi Filter Parameter: parameter, operation, value(s).</summary>
/// <param name="Parameter">Parameter to change; an empty name makes the row inactive.</param>
/// <param name="Operation">"Prefix", "Suffix", "Replace", "Set" or "Delete".</param>
/// <param name="Value">The value (the text to find, for Replace).</param>
/// <param name="Replacement">The replacement text (Replace only).</param>
public sealed record ParameterEditRow(string Parameter, string Operation, string Value, string Replacement);

/// <summary>What the Revit side should call to apply one edit to one parameter.</summary>
public enum ParameterWriteKind
{
    /// <summary>Nothing can be written; see <see cref="ParameterWrite.Error"/>.</summary>
    Refused,

    /// <summary><c>Set(string)</c> with <see cref="ParameterWrite.Text"/>.</summary>
    Text,

    /// <summary><c>Set(int)</c> with <see cref="ParameterWrite.Whole"/>.</summary>
    Whole,

    /// <summary><c>Set(double)</c> with <see cref="ParameterWrite.Real"/> (internal units).</summary>
    Real,

    /// <summary>
    /// <c>SetValueString(text)</c> (Revit parses units), falling back to <see cref="ParameterWrite.Whole"/> or
    /// <see cref="ParameterWrite.Real"/> as a raw value when Revit refuses and a fallback exists.
    /// </summary>
    ValueString,

    /// <summary><c>Set(new ElementId(...))</c> with <see cref="ParameterWrite.Whole"/>; -1 clears.</summary>
    Reference,
}

/// <summary>A planned parameter write.</summary>
/// <param name="Kind">Which setter to call.</param>
/// <param name="Text">Text for Text and ValueString.</param>
/// <param name="Whole">Value for Whole and Reference, and the ValueString fallback on an integer parameter.</param>
/// <param name="Real">Value for Real, and the ValueString fallback on a real-number parameter.</param>
/// <param name="Error">Why nothing can be written (Refused only).</param>
public sealed record ParameterWrite(ParameterWriteKind Kind, string Text = "", long? Whole = null, double? Real = null, string Error = "")
{
    /// <summary>A refusal with a reason.</summary>
    public static ParameterWrite Refuse(string error) => new(ParameterWriteKind.Refused, Error: error);
}

/// <summary>
/// The edit operations of One/Multi Filter Parameter: the live preview text and the write plan.
/// </summary>
/// <remarks>
/// Ported from <c>_edit_values_map</c> / <c>_execute_edit</c> (One) and
/// <c>_apply_single_modification</c> (Multi), unified on One's behaviour, which was the more
/// complete of the two: Set accepts yes/no words for Integer parameters and "[id] name" for
/// element parameters.
/// </remarks>
public static class ParameterEdit
{
    /// <summary>Prefix the current value.</summary>
    public const string Prefix = "Prefix";

    /// <summary>Append to the current value.</summary>
    public const string Suffix = "Suffix";

    /// <summary>Replace text in the current value.</summary>
    public const string Replace = "Replace";

    /// <summary>Set a new value.</summary>
    public const string Set = "Set";

    /// <summary>Clear the value.</summary>
    public const string Delete = "Delete";

    /// <summary>Every operation, in the order the combo shows them (Set is the default).</summary>
    public static ReadOnlyCollection<string> Operations { get; } = new([Prefix, Suffix, Replace, Set, Delete]);

    /// <summary>What the value would read after the edit, for the preview column.</summary>
    public static string Preview(string current, string operation, string? value, string? replacement)
    {
        current ??= string.Empty;
        value ??= string.Empty;
        return operation switch
        {
            Delete => "(deleted)",
            Prefix => value + current,
            Suffix => current + value,
            Replace => value.Length > 0 ? current.Replace(value, replacement ?? string.Empty, StringComparison.Ordinal) : current,
            Set => value,
            _ => current,
        };
    }

    /// <summary>
    /// How to apply <paramref name="operation"/> to a parameter stored as <paramref name="storage"/>
    /// whose current text value is <paramref name="currentText"/> (<c>AsString()</c> for text).
    /// </summary>
    public static ParameterWrite Plan(ParameterStorage storage, string? currentText, string operation, string? value, string? replacement)
    {
        value ??= string.Empty;
        switch (operation)
        {
            case Delete:
                return storage switch
                {
                    ParameterStorage.Text => new ParameterWrite(ParameterWriteKind.Text, string.Empty),
                    ParameterStorage.Whole => new ParameterWrite(ParameterWriteKind.Whole, Whole: 0),
                    ParameterStorage.Real => new ParameterWrite(ParameterWriteKind.Real, Real: 0.0),
                    ParameterStorage.Reference => new ParameterWrite(ParameterWriteKind.Reference, Whole: -1),
                    _ => ParameterWrite.Refuse("Cannot delete this parameter type"),
                };
            case Prefix or Suffix or Replace:
                if (storage != ParameterStorage.Text)
                {
                    return ParameterWrite.Refuse($"Operation '{operation}' needs a text parameter");
                }

                if (operation == Replace && value.Length == 0)
                {
                    return ParameterWrite.Refuse("Empty search string");
                }

                return new ParameterWrite(ParameterWriteKind.Text, Preview(currentText ?? string.Empty, operation, value, replacement));
            case Set:
                return PlanSet(storage, value);
            default:
                return ParameterWrite.Refuse("Unknown operation");
        }
    }

    /// <summary>The leading "[123]" of an element value as a number, or null.</summary>
    public static long? BracketInt(string? text)
    {
        if (string.IsNullOrEmpty(text) || text[0] != '[')
        {
            return null;
        }

        var end = text.IndexOf(']', StringComparison.Ordinal);
        return end >= 1 && long.TryParse(text[1..end].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) ? id : null;
    }

    private static ParameterWrite PlanSet(ParameterStorage storage, string value)
    {
        switch (storage)
        {
            case ParameterStorage.Whole:
                switch (value.Trim().ToLowerInvariant())
                {
                    case "yes" or "true" or "1" or "on":
                        return new ParameterWrite(ParameterWriteKind.Whole, Whole: 1);
                    case "no" or "false" or "0" or "off":
                        return new ParameterWrite(ParameterWriteKind.Whole, Whole: 0);
                }

                // Revit's own parsing first ("1200 mm" on a length stored as an integer); a
                // plain number second, truncated like int(float(...)).
                return new ParameterWrite(ParameterWriteKind.ValueString, value,
                    Whole: PyText.TryFloat(value, out var whole) && Math.Abs(whole) < int.MaxValue ? (long)Math.Truncate(whole) : null);
            case ParameterStorage.Real:
                return new ParameterWrite(ParameterWriteKind.ValueString, value, Real: PyText.TryFloat(value, out var real) ? real : null);
            case ParameterStorage.Reference:
                var id = BracketInt(value.Trim());
                if (id is null && PyText.TryFloat(value, out var asNumber))
                {
                    id = (long)Math.Truncate(asNumber);
                }

                return id is { } found
                    ? new ParameterWrite(ParameterWriteKind.Reference, Whole: found)
                    : ParameterWrite.Refuse($"'{value}' is not an element id; pick a value like \"[311] Level 1\"");
            default:
                return new ParameterWrite(ParameterWriteKind.Text, value);
        }
    }
}
