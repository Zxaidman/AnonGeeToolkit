using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using AnonGee.Core.Filters.Parameters;

namespace AnonGee.Core.Filters.Combine;

/// <summary>The four ways Parameter Combination builds a value.</summary>
public enum CombineMode
{
    /// <summary>Combine source parameters (and optional maths) into the target.</summary>
    Formula,

    /// <summary>Substitute text in the existing value.</summary>
    FindReplace,

    /// <summary>Wrap the existing value.</summary>
    Affix,

    /// <summary>Number the ticked elements from a start value and step.</summary>
    Sequence,
}

/// <summary>One parameter of one element as Parameter Combination reads it.</summary>
/// <param name="Storage">How the parameter stores its value.</param>
/// <param name="Text">
/// The value as text: "Yes"/"No" for a yes/no, a real number in display units with six
/// significant digits ("3000", "1.23457e+06"), the integer, or the string ("" when unset).
/// </param>
/// <param name="NumberText">
/// The value as a number, as Python's <c>str()</c> wrote it ("3000.0" for a real, "5" for an integer,
/// the string read as a number, else "0.0").
/// </param>
/// <param name="IsReadOnly">True when it cannot be a target.</param>
public sealed record CombineValue(ParameterStorage Storage, string Text, string NumberText, bool IsReadOnly)
{
    /// <summary>True for Integer and Double parameters.</summary>
    public bool IsNumeric => Storage is ParameterStorage.Whole or ParameterStorage.Real;
}

/// <summary>Everything the preview needs from the window.</summary>
/// <param name="Target">Target parameter name (instance name, or "[Type] name").</param>
/// <param name="Mode">How the value is built.</param>
/// <param name="TextCase">"Keep Original", "UPPERCASE", "lowercase" or "Title Case".</param>
/// <param name="Formula">Formula text with {Parameter} tokens.</param>
/// <param name="EvaluateMath">Evaluate the maths between quoted text (text targets).</param>
/// <param name="Find">Find &amp; Replace: text to find.</param>
/// <param name="Replace">Find &amp; Replace: replacement.</param>
/// <param name="Prefix">Prefix / Suffix: prefix.</param>
/// <param name="Suffix">Prefix / Suffix: suffix.</param>
/// <param name="SequenceStart">Sequence: start value ("Door-01").</param>
/// <param name="SequenceStep">Sequence: step, as typed (not a whole number means 1).</param>
public sealed record CombineSettings(
    string Target,
    CombineMode Mode,
    string TextCase = "Keep Original",
    string Formula = "",
    bool EvaluateMath = false,
    string Find = "",
    string Replace = "",
    string Prefix = "",
    string Suffix = "",
    string SequenceStart = "",
    string SequenceStep = "1");

/// <summary>One preview cell: the value to write, or why it cannot be written.</summary>
/// <param name="Text">What the grid shows (the value, or the error message).</param>
/// <param name="Ok">False when the formula failed or the target is missing; Apply refuses.</param>
public sealed record CombinePreview(string Text, bool Ok);

/// <summary>
/// Parameter Combination's rules: the live per-element preview and the check before writing.
/// </summary>
/// <remarks>
/// Ported from <c>Parameter Combine.pushbutton/script.py</c>. Pure: the Revit side reads every
/// element's parameters once (<see cref="CombineValue"/>), and everything after that, including
/// the formula maths, is decided here and tested.
/// </remarks>
public static class ParameterCombination
{
    /// <summary>Name prefix for a type parameter in the parameter lists.</summary>
    public const string TypePrefix = "[Type] ";

    /// <summary>The output text cases, in combo order.</summary>
    public static ReadOnlyCollection<string> TextCases { get; } = new(["Keep Original", "UPPERCASE", "lowercase", "Title Case"]);

    /// <summary>The {Parameter} names in a formula, in order (non-greedy, like <c>\{(.*?)\}</c>).</summary>
    public static IReadOnlyList<string> Variables(string formula)
    {
        var found = new List<string>();
        var at = 0;
        while (formula is not null && at < formula.Length)
        {
            var open = formula.IndexOf('{', at);
            if (open < 0)
            {
                break;
            }

            var close = formula.IndexOf('}', open + 1);
            var newline = formula.IndexOf('\n', open + 1);
            if (close < 0)
            {
                break;
            }

            if (newline >= 0 && newline < close)
            {
                at = newline + 1;
                continue;
            }

            found.Add(formula[(open + 1)..close]);
            at = close + 1;
        }

        return found;
    }

    /// <summary>
    /// The partial "{name" being typed at the end of <paramref name="textBeforeCaret"/>, for the
    /// suggestion list; null when the caret is not inside an open token.
    /// </summary>
    public static string? OpenToken(string textBeforeCaret)
    {
        if (string.IsNullOrEmpty(textBeforeCaret))
        {
            return null;
        }

        var open = textBeforeCaret.LastIndexOf('{');
        if (open < 0 || textBeforeCaret.IndexOf('}', open) >= 0)
        {
            return null;
        }

        return textBeforeCaret[(open + 1)..];
    }

    /// <summary>
    /// The preview of every element, in order. <paramref name="apply"/> says which rows are
    /// ticked: unticked rows show the existing value, and the sequence counts ticked rows only.
    /// </summary>
    public static IReadOnlyList<CombinePreview> Preview(
        IReadOnlyList<IReadOnlyDictionary<string, CombineValue>> elements,
        IReadOnlyList<bool> apply,
        CombineSettings settings)
    {
        ArgumentNullException.ThrowIfNull(elements);
        ArgumentNullException.ThrowIfNull(apply);
        ArgumentNullException.ThrowIfNull(settings);
        var step = long.TryParse(settings.SequenceStep, NumberStyles.AllowLeadingSign | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite,
            CultureInfo.InvariantCulture, out var parsedStep) ? parsedStep : 1;
        var sequence = 0L;
        var previews = new List<CombinePreview>(elements.Count);
        for (var i = 0; i < elements.Count; i++)
        {
            var values = elements[i];
            values.TryGetValue(settings.Target, out var target);
            var existing = target?.Text ?? string.Empty;
            var preview = new CombinePreview(existing, target is not null);
            if (i < apply.Count && apply[i])
            {
                switch (settings.Mode)
                {
                    case CombineMode.Formula when settings.Formula.Trim().Length > 0:
                        preview = Evaluate(values, settings.Target, settings.Formula.Trim(), settings.EvaluateMath);
                        break;
                    case CombineMode.FindReplace when settings.Find.Length > 0:
                        preview = preview with { Text = existing.Replace(settings.Find, settings.Replace, StringComparison.Ordinal) };
                        break;
                    case CombineMode.Affix when settings.Prefix.Length > 0 || settings.Suffix.Length > 0:
                        preview = preview with { Text = settings.Prefix + existing + settings.Suffix };
                        break;
                    case CombineMode.Sequence when settings.SequenceStart.Length > 0:
                        preview = preview with { Text = SequenceValue(settings.SequenceStart, sequence, step) };
                        sequence++;
                        break;
                }
            }

            if (target is not null && !target.IsNumeric && preview.Ok)
            {
                preview = preview with { Text = ApplyCase(preview.Text, settings.TextCase) };
            }

            previews.Add(preview);
        }

        return previews;
    }

    /// <summary>
    /// Why the ticked previews cannot be written, or null when they can: a failed formula, or
    /// text going into a numeric parameter.
    /// </summary>
    public static string? CheckBeforeApply(IReadOnlyList<(long Id, CombinePreview Preview, CombineValue? Target)> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        foreach (var (id, preview, target) in rows)
        {
            if (!preview.Ok)
            {
                return $"Error on ID {id}: {preview.Text}. Please fix the formula before applying.";
            }

            if (target is { IsNumeric: true } && !PyText.TryFloat(preview.Text, out _))
            {
                return $"Format Error: Tried to push text '{preview.Text}' into a numeric parameter (ID {id}).";
            }
        }

        return null;
    }

    /// <summary>The <paramref name="index"/>th sequence value: trailing digits counted and zero-padded, else the step appended.</summary>
    public static string SequenceValue(string start, long index, long step)
    {
        ArgumentNullException.ThrowIfNull(start);
        var cut = start.Length;
        while (cut > 0 && char.IsAsciiDigit(start[cut - 1]))
        {
            cut--;
        }

        if (cut == start.Length)
        {
            return start + (index > 0 ? (index * step).ToString(CultureInfo.InvariantCulture) : string.Empty);
        }

        var digits = start[cut..];
        var number = long.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture) + (index * step);
        return start[..cut] + ZeroFill(number, digits.Length);
    }

    /// <summary>Applies an output text case. Title Case follows Python's <c>str.title()</c>.</summary>
    public static string ApplyCase(string text, string textCase)
    {
        ArgumentNullException.ThrowIfNull(text);
        switch (textCase)
        {
            case "UPPERCASE":
                return text.ToUpperInvariant();
            case "lowercase":
                return text.ToLowerInvariant();
            case "Title Case":
                var built = new StringBuilder(text.Length);
                var previousCased = false;
                foreach (var c in text)
                {
                    var cased = char.IsLetter(c);
                    built.Append(cased ? (previousCased ? char.ToLowerInvariant(c) : char.ToUpperInvariant(c)) : c);
                    previousCased = cased;
                }

                return built.ToString();
            default:
                return text;
        }
    }

    /// <summary>
    /// A number as a formula sees it: Python's <c>str(float)</c> ("600.0", "0.1"), which is what
    /// the Python tool substituted for {Param} when the target was numeric.
    /// </summary>
    public static string NumberText(double value) => PyText.Float(value);

    /// <summary>Python's <c>"{:g}".format(round(value, 6))</c>: six significant digits.</summary>
    public static string FormatG(double value)
    {
        var rounded = Math.Round(value, 6, MidpointRounding.ToEven);
        var text = rounded.ToString("G6", CultureInfo.InvariantCulture);
        return text.Replace("E", "e", StringComparison.Ordinal);
    }

    private static CombinePreview Evaluate(IReadOnlyDictionary<string, CombineValue> values, string target, string formula, bool evaluateMath)
    {
        if (!values.TryGetValue(target, out var targetValue))
        {
            return new CombinePreview("Missing target parameter", false);
        }

        var numeric = targetValue.IsNumeric;
        var expression = formula;
        foreach (var name in Variables(formula))
        {
            var text = values.TryGetValue(name, out var source)
                ? (numeric ? source.NumberText : source.Text)
                : (numeric ? "0.0" : string.Empty);
            expression = expression.Replace("{" + name + "}", text, StringComparison.Ordinal);
        }

        try
        {
            if (numeric)
            {
                var result = SafeMath.Evaluate(expression);
                return targetValue.Storage == ParameterStorage.Whole
                    ? new CombinePreview(SafeMath.Format(result is long l ? l : (long)Math.Round((double)result, MidpointRounding.ToEven)), true)
                    : new CombinePreview(PyText.Float(result is long w ? w : (double)result), true);
            }

            return evaluateMath ? EvaluateText(expression) : new CombinePreview(expression, true);
        }
        catch (Exception ex) when (ex is FormatException or OverflowException)
        {
            return new CombinePreview($"Syntax error: {ex.Message}", false);
        }
    }

    // Text between double quotes is literal; every other non-blank stretch is maths, its
    // surrounding spaces kept: {Width} " x " {Height} reads "600 x 900".
    private static CombinePreview EvaluateText(string expression)
    {
        var parts = expression.Split('"');
        var built = new StringBuilder();
        for (var i = 0; i < parts.Length; i++)
        {
            var part = parts[i];
            if (i % 2 == 1)
            {
                built.Append(part);
                continue;
            }

            var trimmed = part.Trim();
            if (trimmed.Length == 0)
            {
                built.Append(part);
                continue;
            }

            try
            {
                var result = SafeMath.Evaluate(trimmed);
                var shown = result switch
                {
                    double d when d == Math.Floor(d) && !double.IsInfinity(d) && Math.Abs(d) < 1e18 => ((long)d).ToString(CultureInfo.InvariantCulture),
                    double d => PyText.Float(Math.Round(d, 6, MidpointRounding.ToEven)),
                    _ => SafeMath.Format(result),
                };
                var leading = part[..(part.Length - part.TrimStart().Length)];
                var trailing = part[part.TrimEnd().Length..];
                built.Append(leading).Append(shown).Append(trailing);
            }
            catch (Exception ex) when (ex is FormatException or OverflowException)
            {
                return new CombinePreview($"Math error in: {trimmed}", false);
            }
        }

        return new CombinePreview(built.ToString(), true);
    }

    // Python's str(n).zfill(width): the sign stays in front of the padding.
    private static string ZeroFill(long number, int width)
    {
        var digits = Math.Abs(number).ToString(CultureInfo.InvariantCulture);
        var sign = number < 0 ? "-" : string.Empty;
        return sign + digits.PadLeft(Math.Max(0, width - sign.Length), '0');
    }
}
