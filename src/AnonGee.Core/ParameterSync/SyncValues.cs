using System.Globalization;
using AnonGee.Core.Filters.Parameters;

namespace AnonGee.Core.ParameterSync;

/// <summary>What the Revit side writes for one change.</summary>
/// <param name="Kind">Which setter: text, display-unit number, whole number (also Yes/No), element id.</param>
/// <param name="Text">The text, for <see cref="SyncValueKind.Text"/>.</param>
/// <param name="Number">The number in the column's display unit, for <see cref="SyncValueKind.Number"/>.</param>
/// <param name="Whole">The integer, 0/1 for Yes/No, or the element id (-1 clears) for references.</param>
public sealed record SyncWrite(SyncValueKind Kind, string Text = "", double? Number = null, long? Whole = null);

/// <summary>
/// Turns cell text into values and compares values, the same way for the preview and the write,
/// so the preview shows exactly what Apply does.
/// </summary>
/// <remarks>
/// Cell text arrives from <c>WorkbookReader</c>: trimmed, numbers in the invariant culture
/// ("1200.5"). Numbers typed as text in another culture ("1200,5") are read too.
/// </remarks>
public static class SyncValues
{
    /// <summary>Relative tolerance for numbers: display-unit conversions round-trip with noise far below this.</summary>
    public const double RelativeTolerance = 1e-9;

    /// <summary>The value as a cell shows it, for the preview and the baseline sheet.</summary>
    public static string Format(object? value) => value switch
    {
        null => string.Empty,
        double d => d.ToString("R", CultureInfo.InvariantCulture),
        float f => ((double)f).ToString("R", CultureInfo.InvariantCulture),
        long l => l.ToString(CultureInfo.InvariantCulture),
        int i => i.ToString(CultureInfo.InvariantCulture),
        bool b => b ? "Yes" : "No",
        _ => Convert.ToString(value, CultureInfo.InvariantCulture)?.Trim() ?? string.Empty,
    };

    /// <summary>The value Excel should hold: numbers stay numbers so they can be summed and filtered.</summary>
    /// <remarks>Numbers are rounded to 9 decimals so unit-conversion noise (2999.9999999996) never reaches the sheet.</remarks>
    public static object? ToCell(object? value) => value switch
    {
        double d when double.IsFinite(d) => Math.Round(d, 9),
        _ => value,
    };

    /// <summary>
    /// True when two cell texts mean the same value for <paramref name="kind"/>: numbers within
    /// <see cref="RelativeTolerance"/>, Yes/No by meaning, references by id, text exactly.
    /// </summary>
    public static bool Same(SyncValueKind kind, string? a, string? b)
    {
        a = (a ?? string.Empty).Trim();
        b = (b ?? string.Empty).Trim();
        if (string.Equals(a, b, StringComparison.Ordinal))
        {
            return true;
        }

        switch (kind)
        {
            case SyncValueKind.Number:
                return TryNumber(a, out var x) && TryNumber(b, out var y) && Close(x, y);
            case SyncValueKind.WholeNumber:
                return TryNumber(a, out var i) && TryNumber(b, out var j) && Math.Abs(i - j) < 0.5;
            case SyncValueKind.YesNo:
                return TryYesNo(a, out var p) && TryYesNo(b, out var q) && p == q;
            case SyncValueKind.ElementRef:
                return RefId(a) is { } m && RefId(b) is { } n && m == n;
            default:
                return false;
        }
    }

    /// <summary>
    /// Plans the write of cell text <paramref name="text"/> to a <paramref name="kind"/> parameter.
    /// </summary>
    /// <returns>The write, or null and a reason people can act on.</returns>
    public static (SyncWrite? Write, string Error) Plan(SyncValueKind kind, string? text)
    {
        text = (text ?? string.Empty).Trim();
        switch (kind)
        {
            case SyncValueKind.Text:
                return (new SyncWrite(kind, Text: text), string.Empty);
            case SyncValueKind.Number:
                if (text.Length == 0)
                {
                    return (null, "Revit cannot empty a number; type 0 instead");
                }

                return TryNumber(text, out var number)
                    ? (new SyncWrite(kind, Number: number), string.Empty)
                    : (null, $"'{text}' is not a number");
            case SyncValueKind.WholeNumber:
                if (!TryNumber(text, out var whole) || Math.Abs(whole - Math.Round(whole)) > 1e-9 || Math.Abs(whole) > int.MaxValue)
                {
                    return (null, text.Length == 0 ? "Revit cannot empty a whole number; type 0 instead" : $"'{text}' is not a whole number");
                }

                return (new SyncWrite(kind, Whole: (long)Math.Round(whole)), string.Empty);
            case SyncValueKind.YesNo:
                return TryYesNo(text, out var yes)
                    ? (new SyncWrite(kind, Whole: yes ? 1 : 0), string.Empty)
                    : (null, $"'{text}' is not Yes or No");
            case SyncValueKind.ElementRef:
                if (text.Length == 0)
                {
                    return (new SyncWrite(kind, Whole: -1), string.Empty);
                }

                return RefId(text) is { } id
                    ? (new SyncWrite(kind, Whole: id), string.Empty)
                    : (null, $"'{text}' names no element; keep the \"[id]\" at the start, as in \"[311] Level 1\"");
            default:
                return (null, "Unknown value type");
        }
    }

    /// <summary>Reads a number written by Excel (invariant) or typed as text in the current culture.</summary>
    public static bool TryNumber(string? text, out double value)
    {
        text = (text ?? string.Empty).Trim();
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
            || double.TryParse(text, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.CurrentCulture, out value))
        {
            return double.IsFinite(value);
        }

        return false;
    }

    /// <summary>Reads Yes/No words, TRUE/FALSE (Excel booleans) and 1/0.</summary>
    public static bool TryYesNo(string? text, out bool value)
    {
        switch ((text ?? string.Empty).Trim().ToUpperInvariant())
        {
            case "YES" or "Y" or "TRUE" or "1" or "ON":
                value = true;
                return true;
            case "NO" or "N" or "FALSE" or "0" or "OFF":
                value = false;
                return true;
            default:
                value = false;
                return false;
        }
    }

    /// <summary>The id of "[311] Level 1", or of a bare "311"; null otherwise.</summary>
    public static long? RefId(string? text)
    {
        text = (text ?? string.Empty).Trim();
        return ParameterEdit.BracketInt(text)
            ?? (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) ? id : null);
    }

    private static bool Close(double x, double y) =>
        Math.Abs(x - y) <= RelativeTolerance * Math.Max(1.0, Math.Max(Math.Abs(x), Math.Abs(y)));
}
