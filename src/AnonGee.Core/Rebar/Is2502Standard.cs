namespace AnonGee.Core.Rebar;

/// <summary>
/// IS 2502:2019, Code of Practice for Bending and Fixing of Bars for Concrete Reinforcement
/// (Third Revision).
/// </summary>
/// <remarks>
/// Shape table keys are the numeric suffix of Revit's built-in shape families ("M_Rebar Shape XX");
/// several Revit variants map to one IS shape. IS shape numbers (Annex A: 1, 2, 3, 5, 37, ...)
/// appear in the descriptions.
/// </remarks>
public sealed class Is2502Standard : RebarStandard
{
    // Deduction multiplier (× φ) per bend, IS 2502:2019 Clause 5.3. Unlisted angles count as 90°.
    private static readonly Dictionary<int, int> BendMultiplier = new() { [45] = 1, [90] = 2, [135] = 3, [180] = 4 };

    /// <inheritdoc />
    public override RebarStandardKind Kind => RebarStandardKind.IS;

    /// <inheritdoc />
    public override string Name => "IS 2502:2019";

    /// <summary>Unit weights, IS 1786 / IS 2502:2019 Annex A (kg/m).</summary>
    public override IReadOnlyDictionary<int, double> UnitWeights { get; } = new Dictionary<int, double>
    {
        [6] = 0.222, [8] = 0.395, [10] = 0.617, [12] = 0.888,
        [16] = 1.578, [20] = 2.466, [25] = 3.853, [32] = 6.313, [40] = 9.864,
    };

    /// <inheritdoc />
    public override IReadOnlyList<ShapeEntry> Shapes { get; } =
    [
        Shape("00", "00", "A", "A", "Straight bar — IS 2502 Shape 1"),
        Shape("11", "11", "A,B", "A + B - 2*phi", "L-bar, one 90 deg bend — IS 2502 Shape 2"),
        Shape("12", "11", "A,B", "A + B - 2*phi", "L-bar variation, one 90 deg bend — IS 2502 Shape 2"),
        Shape("21", "21", "A,B,C", "A + B + C - 4*phi", "Z-bar, two 90 deg bends same direction — IS 2502 Shape 3"),
        Shape("22", "21", "A,B,C", "A + B + C - 4*phi", "Z-bar variation — IS 2502 Shape 3"),
        Shape("31", "31", "A,B", "2*A + B - 4*phi", "U-bar / hairpin — IS 2502 Shape 5"),
        Shape("32", "31", "A,B", "2*A + B - 4*phi", "U-bar variation — IS 2502 Shape 5"),
        Shape("51", "51", "A,B", "2*(A+B) + 20*phi  [IS 2502:2019 Cl.5.4 — 135 deg hooks]", "Rectangular closed stirrup — IS 2502 Shape 37"),
        Shape("56", "51", "A,B", "2*(A+B) + 20*phi  [IS 2502:2019 Cl.5.4 — 135 deg hooks]", "Rectangular closed stirrup (alt) — IS 2502 Shape 37"),
        Shape("41", "41", "A,B,C", "A + B/sin(45) + C - 2*phi", "Cranked bar 45 deg — IS 2502 Shape 12"),
        Shape("14", "41", "A,B,C", "A + B/sin(45) + C - 2*phi", "Cranked bar 45 deg variation — IS 2502 Shape 12"),
        Shape("44", "44", "A,B,C", "A + B + C - 4*phi", "T-shape / step bar — IS 2502 Shape 7"),
        Shape("61", "61", "A,B", "1.414*(A+B) + 20*phi", "Diagonal link — IS 2502 Shape 47"),
        Shape("77", "77", "D", "pi*D + 20*phi  [IS 2502:2019 Cl.6 lap]", "Circular ring — IS 2502 Shape 77"),
        Shape("80", "80", "D,P", "sqrt((pi*D)^2 + P^2) per pitch", "Helical / spiral bar — IS 2502 Shape 80"),
    ];

    /// <inheritdoc />
    public override IReadOnlyCollection<string> CommonShapes { get; } = ["00", "11", "31", "51", "41"];

    /// <summary>
    /// IS 2502:2019 Clause 5.2: links and stirrups 4φ for every size; main bars 4φ up to 25 mm, 7φ above.
    /// </summary>
    public override int BendDiameterMm(int diameterMm, bool isLink = false) =>
        isLink || diameterMm <= 25 ? 4 * diameterMm : 7 * diameterMm;

    /// <summary>IS 2502:2019 Clause 5.3: 1φ at 45°, 2φ at 90°, 3φ at 135°, 4φ at 180°.</summary>
    public override int BendDeductionPerBendMm(int diameterMm, int angleDegrees) =>
        (BendMultiplier.TryGetValue(angleDegrees, out var m) ? m : 2) * diameterMm;

    /// <inheritdoc />
    public override string CuttingLengthFormula(string shapeCode, IReadOnlyDictionary<string, int> dimensions, int diameterMm)
    {
        ArgumentNullException.ThrowIfNull(dimensions);
        var d = diameterMm;
        string A = Dim(dimensions, "A"), B = Dim(dimensions, "B"), C = Dim(dimensions, "C"), D = Dim(dimensions, "D"), P = Dim(dimensions, "P");
        switch (shapeCode)
        {
            case "00":
                return $"L = A  [IS 2502:2019 Shape 1 — Straight bar]\n  L = {A} mm  (no bend deduction)";
            case "11":
                return $"L = A + B - 2*phi  [IS 2502:2019 Shape 2 — one 90 deg bend]\n"
                     + $"  phi = {N(d)} mm  |  deduction = 2*{N(d)} = {N(2 * d)} mm\n"
                     + $"  L = {A} + {B} - {N(2 * d)} mm";
            case "21":
                return $"L = A + B + C - 4*phi  [IS 2502:2019 Shape 3 — two 90 deg bends]\n"
                     + $"  phi = {N(d)} mm  |  deduction = 4*{N(d)} = {N(4 * d)} mm\n"
                     + $"  L = {A} + {B} + {C} - {N(4 * d)} mm";
            case "31":
                return $"L = 2*A + B - 4*phi  [IS 2502:2019 Shape 5 — U-bar / hairpin]\n"
                     + $"  phi = {N(d)} mm  |  deduction = 4*{N(d)} = {N(4 * d)} mm\n"
                     + $"  L = 2*{A} + {B} - {N(4 * d)} mm";
            case "51":
                return $"L = 2*(A+B) + hook allowance  [IS 2502:2019 Shape 37 — closed stirrup]\n"
                     + $"  Hook = 20*phi per IS 2502:2019 Cl.5.4 (135 deg bend)\n"
                     + $"  Hook = 20*{N(d)} = {N(20 * d)} mm\n"
                     + $"  L = 2*({A}+{B}) + {N(20 * d)} mm";
            case "41":
                return $"L = A + B/sin(45) + C - 2*phi  [IS 2502:2019 Shape 12 — 45 deg crank]\n"
                     + $"  phi = {N(d)} mm  |  deduction = 2*{N(d)} = {N(2 * d)} mm\n"
                     + $"  L approx {A} + {B}*1.4142 + {C} - {N(2 * d)} mm";
            case "44":
                return $"L = A + B + C - 4*phi  [IS 2502:2019 Shape 7 — T/step bar]\n"
                     + $"  phi = {N(d)} mm  |  deduction = 4*{N(d)} = {N(4 * d)} mm\n"
                     + $"  L = {A} + {B} + {C} - {N(4 * d)} mm";
            case "61":
                return $"L = 1.414*(A+B) + 20*phi  [IS 2502 Shape 47 — diagonal link]\n"
                     + $"  L = 1.4142*({A}+{B}) + {N(20 * d)} mm";
            case "77":
                return $"L = pi*D + lap  [IS 2502:2019 Shape 77 / Cl.6 — circular ring]\n"
                     + $"  lap = 20*phi = 20*{N(d)} = {N(20 * d)} mm\n"
                     + $"  L = 3.1416*{D} + {N(20 * d)} mm";
            case "80":
                return $"L = sqrt((pi*D)^2 + P^2) per pitch  [IS 2502:2019 Shape 80 — helical]\n"
                     + $"  D = {D} mm (helix diameter)  |  P = {P} mm (pitch per turn)";
            default:
                return $"L = per IS 2502:2019 shape {shapeCode}  (dims: {DimsText(dimensions)})";
        }
    }
}
