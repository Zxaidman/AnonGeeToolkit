namespace AnonGee.Core.Rebar;

/// <summary>
/// ACI 318-19 / ACI 315-18 / CRSI Detailing Manual: bar bending schedules for the United States.
/// </summary>
/// <remarks>
/// ACI 315 names shapes by type letter (S straight, L, U, Z, T tie, ...) instead of numbers.
/// Weights are metric; imperial bar numbers are kept as their nominal metric diameters.
/// </remarks>
public sealed class Aci315Standard : RebarStandard
{
    // Deduction multiplier (× φ) per bend, ACI 318 / CRSI practice. A 180° hook deducts nothing
    // because the hook length is added separately. Unlisted angles count as 90°.
    private static readonly Dictionary<int, int> BendMultiplier = new() { [45] = 1, [90] = 2, [135] = 2, [180] = 0 };

    /// <inheritdoc />
    public override RebarStandardKind Kind => RebarStandardKind.ACI;

    /// <inheritdoc />
    public override string Name => "ACI 318-19 / CRSI";

    /// <summary>
    /// Unit weights (kg/m, CRSI converted from lb/ft). Includes the common metric sizes so
    /// projects modelled in metric bars never need the density fallback.
    /// </summary>
    public override IReadOnlyDictionary<int, double> UnitWeights { get; } = new Dictionary<int, double>
    {
        [6] = 0.222, [8] = 0.395, [10] = 0.617, [12] = 0.888, [14] = 1.208, [16] = 1.578,
        [18] = 1.998, [20] = 2.466, [22] = 2.985, [25] = 3.854, [28] = 4.834, [30] = 5.550,
        [32] = 6.313, [36] = 7.907, [40] = 9.864,
        [9] = 0.499,   // #3 (9.5 mm)
        [13] = 0.994,  // #4 (12.7 mm)
        [19] = 2.235,  // #6 (19.1 mm)
        [29] = 5.060,  // #9 (28.7 mm)
        [43] = 11.384, // #14 (43.0 mm)
        [57] = 20.240, // #18 (57.3 mm)
    };

    /// <summary>ACI bar number to nominal diameter in mm, for display.</summary>
    public static IReadOnlyDictionary<int, double> BarNumberToDiameterMm { get; } = new Dictionary<int, double>
    {
        [3] = 9.5, [4] = 12.7, [5] = 15.9, [6] = 19.1, [7] = 22.2, [8] = 25.4,
        [9] = 28.7, [10] = 32.3, [11] = 35.8, [14] = 43.0, [18] = 57.3,
    };

    /// <inheritdoc />
    public override IReadOnlyList<ShapeEntry> Shapes { get; } =
    [
        Shape("00", "S", "A", "A", "Straight bar"),
        Shape("11", "L", "A,B", "A + B - 2φ  (one 90° bend)", "L-bar — one 90° bend"),
        Shape("21", "Z", "A,B,C", "A + B + C - 4φ  (two 90° bends, same dir.)", "Z-bar — two 90° bends same direction"),
        Shape("31", "U", "A,B", "2A + B - 4φ  (U-bar)", "U-bar / hairpin"),
        Shape("51", "T", "A,B", "2(A+B) + 12φ  [stirrup hooks per ACI 318-19 Cl.25.7.1.3]", "Closed rectangular tie / stirrup"),
        Shape("14", "C", "A,B,C", "A + B/sin45° + C - 2φ  (crank bar)", "Cranked / trussed bar"),
        Shape("41", "G", "A,B,C", "A + B + C - 3φ", "T-step bar"),
        Shape("77", "R", "D", "π × D + lap  [ACI 318-19 Cl.25.5 for splice]", "Circular ring"),
        Shape("80", "SP", "D,P", "√((πD)² + P²) per pitch", "Spiral / helix"),
    ];

    /// <inheritdoc />
    public override IReadOnlyCollection<string> CommonShapes { get; } = ["S", "L", "T", "U", "C"];

    /// <summary>
    /// ACI 318-19 Table 25.3.1. Standard hooks: 6φ for #3–#8 (≤ 25 mm), 8φ for #9–#11 (≤ 36 mm),
    /// 10φ for #14–#18. Stirrups and ties: 4φ up to #5 (16 mm), 6φ for #6–#8, 8φ above.
    /// </summary>
    public override int BendDiameterMm(int diameterMm, bool isLink = false)
    {
        if (isLink)
        {
            return diameterMm <= 16 ? 4 * diameterMm : diameterMm <= 25 ? 6 * diameterMm : 8 * diameterMm;
        }

        return diameterMm <= 25 ? 6 * diameterMm : diameterMm <= 36 ? 8 * diameterMm : 10 * diameterMm;
    }

    /// <summary>ACI / CRSI practical deductions: φ at 45°, 2φ at 90° and 135°, none at 180°.</summary>
    public override int BendDeductionPerBendMm(int diameterMm, int angleDegrees) =>
        (BendMultiplier.TryGetValue(angleDegrees, out var m) ? m : 2) * diameterMm;

    /// <summary>
    /// Straight extension after a standard hook, ACI 318-19 Table 25.3.1: 12φ after a 90° hook,
    /// 4φ (at least 65 mm) after a 180° hook.
    /// </summary>
    public static int StandardHookLengthMm(int diameterMm, int angleDegrees = 90) =>
        angleDegrees == 180 ? Math.Max(4 * diameterMm, 65) : 12 * diameterMm;

    /// <inheritdoc />
    public override string CuttingLengthFormula(string shapeCode, IReadOnlyDictionary<string, int> dimensions, int diameterMm)
    {
        ArgumentNullException.ThrowIfNull(dimensions);
        var phi = diameterMm;
        string A = Dim(dimensions, "A"), B = Dim(dimensions, "B"), D = Dim(dimensions, "D");
        return shapeCode switch
        {
            "S" => $"L = A = {A} mm  (Straight, no deduction)",
            "L" => $"L = A + B - 2φ  [ACI 315-18]\n  φ = {N(phi)} mm\n  L = {A} + {B} - {N(2 * phi)} mm",
            "T" => $"L = 2(A + B) + hook allowance\n"
                 + $"  = 2({A} + {B}) + {N(12 * phi)} mm  [ACI 318-19 Cl.25.7.1.3]\n"
                 + $"  Hook = 12φ = {N(12 * phi)} mm per leg at 90°",
            "U" => $"L = 2A + B - 4φ\n  = 2×{A} + {B} - {N(4 * phi)} mm",
            "R" => $"L = π × D + lap\n  = 3.1416 × {D} + {N(12 * phi)} mm  [ACI 318-19 Cl.25.5 lap splice]",
            _ => $"L = per ACI 315-18 type {shapeCode}  (dims: {DimsText(dimensions)})",
        };
    }
}
