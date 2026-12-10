namespace AnonGee.Core.Rebar;

/// <summary>Estimates the total bend deduction of a bar from its shape code.</summary>
/// <remarks>Ported from <c>_estimate_bend_deduction</c> in <c>core/rebar_reader.py</c>.</remarks>
public static class BendDeduction
{
    // Bends per Revit shape number: (angle in degrees, how many). Covers built-in shapes 00–98.
    // Shapes not listed are assumed to have two 90° bends.
    private static readonly Dictionary<string, (int Angle, int Count)[]> ShapeBends = new(StringComparer.Ordinal)
    {
        ["00"] = [], ["01"] = [(180, 1)],
        ["11"] = [(90, 1)], ["12"] = [(90, 1)], ["13"] = [(90, 1)],
        ["14"] = [(45, 2)], ["15"] = [(30, 2)],
        ["21"] = [(90, 2)], ["22"] = [(90, 2)], ["23"] = [(90, 2)], ["24"] = [(90, 2)],
        ["25"] = [(90, 2)], ["26"] = [(90, 2), (180, 1)], ["27"] = [(45, 4)],
        ["28"] = [(90, 3)], ["29"] = [(90, 2)],
        ["31"] = [(90, 2)], ["32"] = [(90, 2)], ["33"] = [(90, 2)],
        ["34"] = [(90, 2), (180, 1)], ["35"] = [(90, 2)], ["36"] = [(90, 2)],
        ["41"] = [(45, 2)], ["44"] = [(90, 2)], ["46"] = [(90, 4)],
        ["47"] = [(90, 4), (45, 2)],
        ["51"] = [(90, 2), (135, 2)], ["56"] = [(90, 2), (135, 2)],
        ["60"] = [(180, 1)], ["61"] = [(90, 4), (135, 2)],
        ["63"] = [(60, 3)], ["64"] = [(90, 4)], ["67"] = [(90, 5)],
        ["75"] = [(180, 1)], ["77"] = [], ["80"] = [],
        ["98"] = [],
    };

    /// <summary>
    /// Total deduction in mm for a bar of <paramref name="shapeCode"/>. Custom 99xx shapes and
    /// rings/helices (77, 80) return 0: their deduction is unknown or not applicable.
    /// </summary>
    /// <remarks>
    /// The table is keyed by Revit shape number, so for ACI (letter codes) every bar uses the
    /// default two 90° bends, as the Python tool did.
    /// </remarks>
    public static int EstimateMm(string shapeCode, int diameterMm, RebarStandard standard)
    {
        ArgumentNullException.ThrowIfNull(standard);
        shapeCode ??= string.Empty;
        if (shapeCode.StartsWith("99", StringComparison.Ordinal) || shapeCode is "77" or "80")
        {
            return 0;
        }

        var bends = ShapeBends.TryGetValue(shapeCode, out var known) ? known : [(90, 2)];
        return bends.Sum(b => standard.BendDeductionPerBendMm(diameterMm, b.Angle) * b.Count);
    }
}
