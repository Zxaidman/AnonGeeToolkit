using System.Text.RegularExpressions;

namespace AnonGee.Core.Rebar;

/// <summary>A shape resolved against a standard.</summary>
/// <param name="Code">Shape code written to the schedule.</param>
/// <param name="Description">Plain-language description.</param>
/// <param name="Formula">General formula from the shape table, or a stub for shapes the standard lacks.</param>
public sealed record ResolvedShape(string Code, string Description, string Formula);

/// <summary>
/// Maps a Revit rebar shape name ("M_Rebar Shape 51", "M_00") to a standard's shape code.
/// Never fails: every shape gets a usable code and description.
/// </summary>
/// <remarks>
/// Three tiers, highest priority first:
/// <list type="number">
/// <item>the user's override map (shape name → code);</item>
/// <item>the standard's shape table (code, then suffix, then any key contained in the name);</item>
/// <item>the universal fallback: the name's number used directly as the code, described from
/// Revit's built-in shape library, so unusual shapes never show as "??".</item>
/// </list>
/// Ported from <c>core/shape_resolver.py</c>.
/// </remarks>
public static partial class ShapeResolver
{
    /// <summary>Descriptions of every Revit built-in shape M_Rebar Shape 00–98, for shapes a standard's table lacks.</summary>
    public static IReadOnlyDictionary<string, string> UniversalShapes { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["00"] = "Straight bar",
        ["01"] = "Straight bar with hook one end",
        ["11"] = "L-bar — one 90 deg bend",
        ["12"] = "L-bar — one 90 deg bend (short leg)",
        ["13"] = "L-bar — one 90 deg bend (long leg)",
        ["14"] = "Cranked bar — 45 deg crank",
        ["15"] = "Cranked bar — 30 deg crank",
        ["21"] = "Z-bar — two 90 deg bends same direction",
        ["22"] = "Z-bar — two 90 deg bends (offset)",
        ["23"] = "Z-bar — two 90 deg bends (long offset)",
        ["24"] = "S-bar — two 90 deg bends opposite direction",
        ["25"] = "Step bar — two bends",
        ["26"] = "Step bar with hook",
        ["27"] = "Trussed bar — double cranked",
        ["28"] = "Step bar — three bends",
        ["29"] = "Step bar variation",
        ["31"] = "U-bar / hairpin — two 90 deg bends",
        ["32"] = "U-bar — two 90 deg bends (wide)",
        ["33"] = "U-bar — two 90 deg bends (equal legs)",
        ["34"] = "U-bar with hook",
        ["35"] = "U-bar variation",
        ["36"] = "U-bar — deep",
        ["41"] = "Cranked bar — 45 deg crank (main bar)",
        ["44"] = "T-shape / step bar",
        ["46"] = "Four-bend bar",
        ["47"] = "Diagonal link",
        ["51"] = "Rectangular closed stirrup / link",
        ["56"] = "Rectangular closed stirrup (alternate hook)",
        ["60"] = "Circular ring",
        ["61"] = "Spiral link",
        ["63"] = "Triangular link",
        ["64"] = "Rhombus / diamond link",
        ["67"] = "Polygonal link",
        ["75"] = "Helical / spiral bar (lap end)",
        ["77"] = "Circular ring (full overlap)",
        ["80"] = "Helical bar",
        ["98"] = "Complex / non-standard shape",
    };

    private static readonly string[] Prefixes = ["m_rebar shape ", "rebar shape ", "m_", "rebar_shape_"];

    /// <summary>Resolves <paramref name="shapeName"/> against <paramref name="standard"/>.</summary>
    /// <param name="shapeName">Revit shape family name, or the text of the shape override parameter.</param>
    /// <param name="standard">The schedule's standard.</param>
    /// <param name="overrides">Optional user map: shape name → code (compared normalised).</param>
    public static ResolvedShape Resolve(string shapeName, RebarStandard standard, IReadOnlyDictionary<string, string>? overrides = null)
    {
        ArgumentNullException.ThrowIfNull(standard);
        shapeName ??= string.Empty;
        var norm = Normalise(shapeName);

        // "M_Rebar Shape 51" → "51", "M_Rebar Shape 14a" → "14", "M_T1" → "01".
        var digits = FirstNumber().Match(shapeName);
        var suffix = digits.Success ? digits.Value.PadLeft(2, '0') : null;

        // Tier 1: user override.
        if (overrides is not null)
        {
            foreach (var (name, code) in overrides)
            {
                if (Normalise(name) == norm)
                {
                    var entry = standard.Shapes.FirstOrDefault(s => s.Key == code);
                    return new ResolvedShape(code, entry?.Description ?? "User override", entry?.Formula ?? string.Empty);
                }
            }
        }

        // Tier 2a: the name is a code of the standard.
        var match = standard.Shapes.FirstOrDefault(s => norm == Normalise(s.Code))

            // 2b: the name ends with a table key.
            ?? standard.Shapes.FirstOrDefault(s => norm.EndsWith(s.Key, StringComparison.Ordinal))

            // 2c: the name's number is a table key.
            ?? (suffix is null ? null : standard.Shapes.FirstOrDefault(s => s.Key == suffix))

            // 2d: any table key appears inside the name.
            ?? standard.Shapes.FirstOrDefault(s => norm.Contains(s.Key, StringComparison.Ordinal));
        if (match is not null)
        {
            return new ResolvedShape(match.Code, match.Description, match.Formula);
        }

        // Tier 3: universal fallback, the number itself is the code.
        if (suffix is not null)
        {
            var description = UniversalShapes.TryGetValue(suffix, out var known) ? known : $"Shape {suffix} — refer to Revit shape library";
            return new ResolvedShape(suffix, description, $"L = per shape {suffix} — verify dimensions A/B/C/D in model");
        }

        var clean = shapeName.Trim();
        clean = clean.Length == 0 ? "Unknown" : clean;
        return new ResolvedShape(clean, $"Non-standard shape: {clean}", string.Empty);
    }

    /// <summary>Lower case, family prefixes removed, letters and digits only: "M_Rebar Shape 51" → "51".</summary>
    public static string Normalise(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
#pragma warning disable CA1308 // Shape names are compared as lower-case ASCII keys, as the Python tool did.
        var n = name.ToLowerInvariant();
#pragma warning restore CA1308
        foreach (var prefix in Prefixes)
        {
            n = n.Replace(prefix, string.Empty, StringComparison.Ordinal);
        }

        return new string(n.Where(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9')).ToArray());
    }

    [GeneratedRegex(@"\d+", RegexOptions.CultureInvariant)]
    private static partial Regex FirstNumber();
}
