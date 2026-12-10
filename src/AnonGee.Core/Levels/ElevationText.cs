using System.Globalization;
using System.Text;

namespace AnonGee.Core.Levels;

/// <summary>
/// Reads level marks out of single lines of drawing text: <c>FFL +3.500</c>, <c>TOS -1.200</c>,
/// <c>± 0.00</c>, <c>LVL. +3500</c>, <c>EL. 3.50 M</c>, <c>RL 100.500</c>, <c>TERRACE +14'-6"</c>.
/// </summary>
/// <remarks>
/// Ported from AutoLevel's <c>textparse.py</c>. The scanner is hand-rolled rather than a regular
/// expression because the shapes on structural drawings are easier to reason about one character
/// at a time: a sign may be separated from its digits by spaces, a comma is a decimal point, and a
/// feet mark changes how everything after it is read. Whole-set reasoning (unit inference,
/// position cross-check, merging) lives in <see cref="ElevationDetector"/>.
/// </remarks>
public static class ElevationText
{
    private const string Digits = "0123456789";
    private const string Signs = "+-±−";          // + - ± − (unicode minus)
    private const string MinusSigns = "-−";
    private const string Separators = ".,";

    // Drawing text is full of non-breaking spaces: CAD editors emit them between a level word
    // and its value. They are whitespace here, exactly like a space.
    private const string Spaces = " \t ";
    private const string Dashes = "-–—";
    private const string NameStrip = Spaces + ":;" + Dashes + "_.,()[]{}<>|/\\\"'*=~";

    /// <summary>Millimetres per metre.</summary>
    public const double MmPerMetre = 1000.0;

    /// <summary>Millimetres per foot, exactly.</summary>
    public const double MmPerFoot = 304.8;

    /// <summary>Millimetres per inch, exactly.</summary>
    public const double MmPerInch = 25.4;

    // Unit suffixes written after the number. Longest first: "mm" must beat "m".
    private static readonly string[] UnitTokens = ["mm", "cm", "m", "ft", "in"];

    /// <summary>
    /// Millimetres per unit, by unit key. "ftin" is not a unit anyone writes: it marks a run the
    /// scanner already resolved to millimetres (12'-6" and friends), so its factor is 1 and it is
    /// never converted twice.
    /// </summary>
    public static IReadOnlyDictionary<string, double> UnitFactors { get; } = new Dictionary<string, double>(StringComparer.Ordinal)
    {
        ["ftin"] = 1.0,
        ["mm"] = 1.0,
        ["cm"] = 10.0,
        ["m"] = MmPerMetre,
        ["ft"] = MmPerFoot,
        ["in"] = MmPerInch,
    };

    // Words that mean "this text is about a height". Hitting one is the single strongest
    // confidence signal a line can carry.
    private static readonly HashSet<string> LevelWords = new(StringComparer.Ordinal)
    {
        "FFL", "SFL", "SSL", "FGL", "TOS", "TOC", "TOB", "TOW", "BOS", "USL",
        "LVL", "LEVEL", "LEVELS", "EL", "ELEV", "ELEVATION", "RL", "FL", "GL",
        "FLOOR", "STOREY", "STORY", "SLAB", "DECK", "PLINTH", "TERRACE", "ROOF",
        "PARAPET", "BASEMENT", "MEZZANINE", "PODIUM", "STILT", "GROUND", "GRD",
        "CEILING", "COPING", "LANDING", "SILL", "SOFFIT", "DATUM", "PLATFORM",
    };

    // Short floor codes that name a storey without spelling it out.
    private static readonly HashSet<string> FloorCodes = new(StringComparer.Ordinal)
    {
        "GF", "FF", "SF", "TF", "LG", "UG", "GRD", "BF", "RF", "TR", "PH",
        "B1", "B2", "B3", "B4", "L1", "L2", "L3", "L4", "L5",
    };

    // ── text cleanup ─────────────────────────────────────────────────

    /// <summary>
    /// Drops DXF MTEXT formatting so the scanner sees plain characters.
    /// </summary>
    /// <remarks>
    /// MTEXT arrives as <c>{\fArial|b0|i0;FFL \P+3.500}</c>: brace groups carry the formatting,
    /// <c>\P</c> is a paragraph break, and <c>\f</c>/<c>\H</c>/<c>\C</c> style codes run until a
    /// semicolon. Everything else survives untouched.
    /// </remarks>
    public static string StripMTextCodes(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var output = new StringBuilder(text.Length);
        var i = 0;
        var n = text.Length;
        while (i < n)
        {
            var ch = text[i];
            if (ch == '\\' && i + 1 < n)
            {
                var next = text[i + 1];
                if (next is 'P' or 'p')
                {
                    output.Append('\n');
                    i += 2;
                    continue;
                }

                if ("fFhHcCqQwWtTaA".Contains(next, StringComparison.Ordinal))
                {
                    // Formatting run: skip to the terminating semicolon.
                    var j = i + 2;
                    while (j < n && text[j] != ';')
                    {
                        j++;
                    }

                    i = j + 1;
                    continue;
                }

                if (next is '{' or '}' or '\\')
                {
                    output.Append(next);
                    i += 2;
                    continue;
                }

                i += 2;
                continue;
            }

            if (ch is '{' or '}')
            {
                i++;
                continue;
            }

            output.Append(ch);
            i++;
        }

        return output.ToString();
    }

    /// <summary>Splits a text blob into non-empty, trimmed lines, MTEXT codes already removed.</summary>
    public static IReadOnlyList<string> SplitLines(string? text)
    {
        var cleaned = StripMTextCodes(text);
        var lines = new List<string>();
        foreach (var chunk in cleaned.Replace('\r', '\n').Split('\n'))
        {
            var line = chunk.Trim();
            if (line.Length > 0)
            {
                lines.Add(line);
            }
        }

        return lines;
    }

    /// <summary>True when the line names a height (FFL, LVL, TERRACE, ...).</summary>
    public static bool HasLevelWord(string text) => Words(text).Any(LevelWords.Contains);

    /// <summary>True when the line carries a short storey code (GF, 2F, B1, ...).</summary>
    public static bool HasFloorCode(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (Words(text).Any(FloorCodes.Contains))
        {
            return true;
        }

        var upper = text.ToUpperInvariant();
        for (var i = 0; i < upper.Length; i++)
        {
            if (IsDigit(upper[i]) && i + 1 < upper.Length && upper[i + 1] == 'F')
            {
                var after = i + 2 < upper.Length ? upper[i + 2] : ' ';
                if (!char.IsLetter(after))
                {
                    return true;
                }
            }
        }

        return false;
    }

    // ── per-line parsing ─────────────────────────────────────────────

    /// <summary>
    /// Parses one line into a raw candidate, or null when the line holds no level mark.
    /// The elevation is still in drawing units; <see cref="ElevationDetector.Detect"/> settles the unit.
    /// </summary>
    /// <param name="text">One line of text.</param>
    /// <param name="unitHint">Unit to record when the text names none.</param>
    /// <param name="requireEvidence">
    /// When true, a bare number needs a sign, a unit, a level word or two decimals to count.
    /// Without this gate every number on a drawing becomes a level.
    /// </param>
    /// <param name="source">Where the line came from.</param>
    public static ElevationCandidate? ParseLine(string? text, string? unitHint = null, bool requireEvidence = true, string source = "")
    {
        var line = (text ?? string.Empty).Trim();
        if (line.Length == 0)
        {
            return null;
        }

        var numbers = ScanNumbers(line);
        if (numbers.Count == 0)
        {
            return null;
        }

        var keyword = HasLevelWord(line);
        var floorCode = HasFloorCode(line);

        ScannedNumber? best = null;
        var bestScore = int.MinValue;
        foreach (var number in numbers)
        {
            var score = ScoreNumber(number, keyword, floorCode);
            if (best is null || score > bestScore)
            {
                best = number;
                bestScore = score;
            }
        }

        if (best is null || best.DimensionPair || (best.LetterPrefix && !best.Signed))
        {
            return null;
        }

        // Evidence gate: without it every drawing number becomes a level.
        if (requireEvidence && !(best.Signed || best.Unit is not null || keyword || best.Decimals >= 2))
        {
            return null;
        }

        var magnitude = best.Negative ? -best.Magnitude : best.Magnitude;
        var name = CleanName(line[..best.Start] + " " + line[best.End..]);

        var reasons = new List<string>();
        var confidence = 5;
        if (keyword)
        {
            confidence += 40;
            reasons.Add("level keyword");
        }

        if (best.Signed)
        {
            confidence += 20;
            reasons.Add("signed value");
        }

        if (best.Unit is not null)
        {
            confidence += 20;
            reasons.Add("explicit unit");
        }

        if (best.Decimals is 2 or 3)
        {
            confidence += 10;
            reasons.Add(string.Create(CultureInfo.InvariantCulture, $"{best.Decimals} decimals"));
        }

        if (name.Length > 0)
        {
            confidence += 10;
            reasons.Add("named");
        }

        if (floorCode)
        {
            confidence += 5;
            reasons.Add("floor code");
        }

        if (best.LetterPrefix)
        {
            confidence -= 25;
            reasons.Add("glued to a letter");
        }

        return new ElevationCandidate(name, magnitude, line, Math.Clamp(confidence, 5, 100), reasons, source)
        {
            Unit = best.Unit ?? unitHint,
            ExplicitUnit = best.Unit is not null,
            HasSign = best.Signed,
        };
    }

    /// <summary>
    /// Parses one typed elevation, as the table's inline editor and the option boxes do.
    /// </summary>
    /// <remarks>
    /// Accepts everything the detector accepts: <c>3500</c>, <c>3.5 m</c>, <c>+3.500</c>,
    /// <c>11'-6"</c>, <c>-1200</c>. A bare number means <paramref name="unitHint"/>.
    /// </remarks>
    /// <returns>Millimetres, or null when there is no number in the text.</returns>
    public static double? ParseElevationInput(string? text, string? unitHint = "mm")
    {
        var line = (text ?? string.Empty).Trim();
        if (line.Length == 0)
        {
            return null;
        }

        var numbers = ScanNumbers(line);
        if (numbers.Count == 0)
        {
            return null;
        }

        var number = numbers[0];
        var magnitude = number.Negative ? -number.Magnitude : number.Magnitude;
        var unit = number.Unit ?? (string.IsNullOrEmpty(unitHint) ? "mm" : unitHint);
        if (!UnitFactors.TryGetValue(unit, out var factor))
        {
            factor = 1.0;
        }

        return magnitude * factor;
    }

    /// <summary>Millimetres as a right-alignable string with no thousands separators ("3500").</summary>
    public static string FormatMm(double? valueMm, int decimals = 0)
    {
        if (valueMm is not { } value)
        {
            return "—";
        }

        return value.ToString(decimals <= 0 ? "F0" : "F" + decimals.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
    }

    /// <summary>Millimetres in the <c>+3.500</c> notation drawings actually use (± for zero).</summary>
    public static string FormatMetres(double? valueMm)
    {
        if (valueMm is not { } value)
        {
            return "—";
        }

        var metres = value / MmPerMetre;
        var sign = metres > 0 ? "+" : (metres < 0 ? "-" : "±");
        return sign + Math.Abs(metres).ToString("F3", CultureInfo.InvariantCulture);
    }

    // ── number scanning ──────────────────────────────────────────────

    /// <summary>A number-looking run in a line, with the context that ranks it.</summary>
    internal sealed class ScannedNumber
    {
        public int Start { get; set; }

        public int End { get; set; }

        public string Raw { get; set; } = string.Empty;

        public double Magnitude { get; set; }

        public bool Negative { get; set; }

        public bool Signed { get; set; }

        public string? Unit { get; set; }

        public int Decimals { get; set; }

        public bool LetterPrefix { get; set; }

        public bool DimensionPair { get; set; }
    }

    /// <summary>Every number-looking run in <paramref name="text"/>, in order.</summary>
    internal static List<ScannedNumber> ScanNumbers(string text)
    {
        var numbers = new List<ScannedNumber>();
        var n = text.Length;
        var i = 0;
        while (i < n)
        {
            var ch = text[i];
            var signed = false;
            var negative = false;
            var start = i;
            if (Signs.Contains(ch, StringComparison.Ordinal))
            {
                var j = i + 1;
                while (j < n && IsSpace(text[j]))
                {
                    j++;
                }

                if (j < n && (IsDigit(text[j]) || (IsSeparator(text[j]) && j + 1 < n && IsDigit(text[j + 1]))))
                {
                    signed = true;
                    negative = MinusSigns.Contains(ch, StringComparison.Ordinal);
                    i = j;
                }
                else
                {
                    i++;
                    continue;
                }
            }
            else if (!IsDigit(ch))
            {
                i++;
                continue;
            }

            var read = ReadUnsigned(text, i);
            if (read is null)
            {
                i++;
                continue;
            }

            var (magnitude, decimals, end) = read.Value;
            var number = new ScannedNumber
            {
                Start = start,
                Signed = signed,
                Negative = negative,
                Decimals = decimals,
            };

            // Feet-and-inches beats every other reading of the same run.
            var feetEnd = end;
            while (feetEnd < n && IsSpace(text[feetEnd]))
            {
                feetEnd++;
            }

            if (feetEnd < n && text[feetEnd] is '\'' or '’' or '′')
            {
                var (millimetres, inchesEnd) = ReadFeetInches(text, feetEnd + 1, magnitude);
                number.Magnitude = millimetres;
                number.Unit = "ftin";
                number.End = inchesEnd;
                number.Raw = text[start..inchesEnd].Trim();
                number.LetterPrefix = LetterBefore(text, start);
                numbers.Add(number);
                i = inchesEnd;
                continue;
            }

            var (unit, endWithUnit) = ReadUnit(text, end);
            if (unit is not null)
            {
                end = endWithUnit;
            }

            number.Magnitude = magnitude;
            number.Unit = unit;
            number.End = end;
            number.Raw = text[start..end].Trim();
            number.LetterPrefix = LetterBefore(text, start);
            number.DimensionPair = DimensionNeighbour(text, start, end);
            numbers.Add(number);
            i = end;
        }

        return numbers;
    }

    /// <summary>
    /// Reads <c>digits[.,digits]</c> at <paramref name="i"/>. A comma is a decimal point, not a
    /// thousands separator: level marks write <c>+3,500</c> for three and a half metres far more
    /// often than they write three thousand five hundred of anything.
    /// </summary>
    private static (double Value, int Decimals, int End)? ReadUnsigned(string text, int i)
    {
        var n = text.Length;
        var start = i;
        var whole = new StringBuilder();
        while (i < n && IsDigit(text[i]))
        {
            whole.Append(text[i]);
            i++;
        }

        var fraction = new StringBuilder();
        if (i < n && IsSeparator(text[i]) && i + 1 < n && IsDigit(text[i + 1]))
        {
            i++;
            while (i < n && IsDigit(text[i]))
            {
                fraction.Append(text[i]);
                i++;
            }
        }

        if ((whole.Length == 0 && fraction.Length == 0) || i == start)
        {
            return null;
        }

        var value = whole.Length == 0 ? 0.0 : double.Parse(whole.ToString(), NumberStyles.None, CultureInfo.InvariantCulture);
        if (fraction.Length > 0)
        {
            value += double.Parse(fraction.ToString(), NumberStyles.None, CultureInfo.InvariantCulture) / Math.Pow(10.0, fraction.Length);
        }

        return (value, fraction.Length, i);
    }

    /// <summary>Reads a trailing unit word at <paramref name="i"/>; (null, i) when there is none.</summary>
    private static (string? Unit, int End) ReadUnit(string text, int i)
    {
        var n = text.Length;
        var j = i;
        while (j < n && IsSpace(text[j]))
        {
            j++;
        }

        foreach (var token in UnitTokens)
        {
            var end = j + token.Length;
            if (end <= n && string.Compare(text, j, token, 0, token.Length, StringComparison.OrdinalIgnoreCase) == 0)
            {
                var after = end < n ? text[end] : ' ';
                if (!char.IsLetter(after))
                {
                    return (token, end);
                }
            }
        }

        return (null, i);
    }

    /// <summary>Reads the inches part of <c>12'-6 1/2"</c>. Returns the total in millimetres and the end.</summary>
    private static (double Millimetres, int End) ReadFeetInches(string text, int i, double feet)
    {
        var n = text.Length;
        var j = i;
        while (j < n && (IsSpace(text[j]) || Dashes.Contains(text[j], StringComparison.Ordinal)))
        {
            j++;
        }

        var inches = 0.0;
        var read = ReadUnsigned(text, j);
        if (read is not null)
        {
            (inches, _, j) = read.Value;

            // Optional vulgar fraction: 6 1/2"
            var k = j;
            while (k < n && (IsSpace(text[k]) || text[k] == '-'))
            {
                k++;
            }

            var numerator = ReadUnsigned(text, k);
            if (numerator is { } num && num.End < n && text[num.End] == '/')
            {
                var denominator = ReadUnsigned(text, num.End + 1);
                if (denominator is { } den && den.Value != 0)
                {
                    inches += num.Value / den.Value;
                    j = den.End;
                }
            }
        }

        while (j < n && IsSpace(text[j]))
        {
            j++;
        }

        if (j < n && text[j] is '"' or '”' or '″')
        {
            j++;
        }
        else if (read is null)
        {
            return (feet * MmPerFoot, i);
        }

        return ((feet * MmPerFoot) + (inches * MmPerInch), j);
    }

    /// <summary>True when the number is glued to a letter: C1, M20, B2.</summary>
    private static bool LetterBefore(string text, int start)
    {
        var j = start - 1;
        while (j >= 0 && Signs.Contains(text[j], StringComparison.Ordinal))
        {
            j--;
        }

        return j >= 0 && char.IsLetter(text[j]);
    }

    /// <summary>True for the <c>400x400</c> / <c>230X450</c> shape: a size, not a height.</summary>
    private static bool DimensionNeighbour(string text, int start, int end)
    {
        if (end < text.Length && text[end] is 'x' or 'X' or '×')
        {
            return true;
        }

        var j = start - 1;
        while (j >= 0 && text[j] is ' ' or '\t')
        {
            j--;
        }

        return j >= 0 && text[j] is 'x' or 'X' or '×';
    }

    /// <summary>Ranks the numbers on a line so the elevation beats the room number.</summary>
    private static int ScoreNumber(ScannedNumber number, bool keyword, bool floorCode)
    {
        var score = 0;
        if (number.Signed)
        {
            score += 40;
        }

        if (number.Unit is not null)
        {
            score += 25;
        }

        if (number.Decimals is 2 or 3)
        {
            score += 20;
        }
        else if (number.Decimals == 1)
        {
            score += 5;
        }

        if (keyword)
        {
            score += 10;
        }

        if (floorCode)
        {
            score += 2;
        }

        if (number.LetterPrefix)
        {
            score -= 45;
        }

        if (number.DimensionPair)
        {
            score -= 60;
        }

        if (number.Magnitude == 0.0)
        {
            score += 15; // "±0.00" is a level mark almost every time.
        }

        return score;
    }

    // ── helpers ──────────────────────────────────────────────────────

    /// <summary>Trims punctuation noise off a name and collapses inner whitespace.</summary>
    private static string CleanName(string text)
    {
        var parts = new List<string>();
        foreach (var token in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            var trimmed = token.Trim(NameStrip.ToCharArray());
            if (trimmed.Length > 0)
            {
                parts.Add(trimmed);
            }
        }

        return string.Join(' ', parts);
    }

    /// <summary>Uppercase alphabetic words, punctuation removed, for keyword tests.</summary>
    private static List<string> Words(string text)
    {
        var output = new List<string>();
        var current = new StringBuilder();
        foreach (var ch in text.ToUpperInvariant())
        {
            if (char.IsLetter(ch))
            {
                current.Append(ch);
            }
            else if (current.Length > 0)
            {
                output.Add(current.ToString());
                current.Clear();
            }
        }

        if (current.Length > 0)
        {
            output.Add(current.ToString());
        }

        return output;
    }

    private static bool IsDigit(char ch) => ch is >= '0' and <= '9';

    private static bool IsSpace(char ch) => Spaces.Contains(ch, StringComparison.Ordinal);

    private static bool IsSeparator(char ch) => Separators.Contains(ch, StringComparison.Ordinal);
}
