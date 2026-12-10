using System.Globalization;
using System.Text;

namespace AnonGee.Core.Structural;

/// <summary>Length units a datum or placement sheet may be written in.</summary>
public enum SheetUnit
{
    /// <summary>Millimetres. The default: every workbook before the unit existed was in mm.</summary>
    Millimetres,

    /// <summary>Metres.</summary>
    Metres,
}

/// <summary>
/// Reading loosely typed cells on the bridge's datum and placement sheets: numbers with
/// units and commas in them, yes/no flags, and units declared in a heading.
/// </summary>
/// <remarks>
/// Every length is millimetres by the time it leaves here. A LEVELS sheet in metres read
/// as millimetres puts the terrace at 16.5 mm and every level inside the slab of the one
/// below; it would build, and look like nothing happened.
/// </remarks>
public static class SheetValues
{
    /// <summary>A cell as trimmed text; null becomes "".</summary>
    public static string Text(string? cell) => (cell ?? string.Empty).Trim();

    /// <summary>
    /// A number, or null. Tolerates "3300 mm" and "1,200": commas are dropped and the
    /// number is read up to the first character that cannot be part of one.
    /// </summary>
    public static double? Number(string? cell)
    {
        if (cell is null)
        {
            return null;
        }

        var text = cell.Trim().Replace(",", string.Empty, StringComparison.Ordinal);
        if (text.Length == 0)
        {
            return null;
        }

        var kept = new StringBuilder();
        foreach (var ch in text)
        {
            if (char.IsDigit(ch) || ch is '+' or '-' or '.')
            {
                kept.Append(ch);
            }
            else if (kept.Length > 0)
            {
                break;
            }
        }

        return double.TryParse(kept.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : null;
    }

    /// <summary>True for yes/y/true/1, false for anything else written, null for a blank.</summary>
    public static bool? YesNo(string? cell)
    {
        if (string.IsNullOrWhiteSpace(cell))
        {
            return null;
        }

        return ScheduleText.Fold(cell) is "yes" or "y" or "true" or "1";
    }

    /// <summary>"mm" or "m" from whatever was written, else <paramref name="fallback"/>.</summary>
    public static SheetUnit NormaliseUnit(string? text, SheetUnit fallback = SheetUnit.Millimetres)
    {
        var folded = ScheduleText.Fold(text);
        if (folded.Length == 0)
        {
            return fallback;
        }

        if (folded.StartsWith("mm", StringComparison.Ordinal) || folded.StartsWith("millim", StringComparison.Ordinal))
        {
            return SheetUnit.Millimetres;
        }

        return folded.StartsWith('m') ? SheetUnit.Metres : fallback;
    }

    /// <summary>
    /// The unit a heading declares in brackets, "Elevation PBP (m)", or null. A column that
    /// names its own unit cannot be misread after half a sheet is rescaled by hand.
    /// </summary>
    public static SheetUnit? UnitInHeader(string? heading)
    {
        var folded = ScheduleText.Fold(heading);
        if (folded.EndsWith("mm", StringComparison.Ordinal) && Bracketed(heading, "mm"))
        {
            return SheetUnit.Millimetres;
        }

        if (folded.EndsWith('m') && Bracketed(heading, "m"))
        {
            return SheetUnit.Metres;
        }

        return null;
    }

    /// <summary>A number in <paramref name="unit"/>, in millimetres.</summary>
    public static double? ToMm(double? value, SheetUnit unit) =>
        value is null ? null : value.Value * (unit == SheetUnit.Metres ? 1000.0 : 1.0);

    /// <summary>
    /// <c>{index: field}</c> for the headings in <paramref name="header"/>, matching each folded
    /// heading as a prefix against the candidates, first field that fits wins. Order the
    /// fields longest-first wherever two share a prefix ("BaseOffset" before "BaseLevel").
    /// </summary>
    public static Dictionary<int, string> HeaderMap(IReadOnlyList<string> header, IReadOnlyList<(string Field, string[] Names)> fields)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(fields);
        var found = new Dictionary<int, string>();
        for (var index = 0; index < header.Count; index++)
        {
            var folded = ScheduleText.Fold(header[index]);
            if (folded.Length == 0)
            {
                continue;
            }

            foreach (var (field, names) in fields)
            {
                if (found.ContainsValue(field))
                {
                    continue;
                }

                if (names.Any(candidate => folded.StartsWith(candidate, StringComparison.Ordinal)))
                {
                    found[index] = field;
                    break;
                }
            }
        }

        return found;
    }

    /// <summary>The cell at <paramref name="index"/>, or null past the end of the row.</summary>
    public static string? Cell(IReadOnlyList<string> row, int index)
    {
        ArgumentNullException.ThrowIfNull(row);
        return index >= 0 && index < row.Count ? row[index] : null;
    }

    private static bool Bracketed(string? text, string suffix) =>
        (text ?? string.Empty).Trim().ToLowerInvariant().EndsWith("(" + suffix + ")", StringComparison.Ordinal);
}
