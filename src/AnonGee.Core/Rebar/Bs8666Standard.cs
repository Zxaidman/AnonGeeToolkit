namespace AnonGee.Core.Rebar;

/// <summary>
/// BS 8666:2020, Scheduling, dimensioning, bending and cutting of steel reinforcement for
/// concrete. Shape codes, bend radii, deductions and formula strings follow the 2020 edition
/// (which supersedes BS 8666:2005).
/// </summary>
public sealed class Bs8666Standard : RebarStandard
{
    // Minimum scheduling RADIUS r (not diameter) per bar size, BS 8666:2020 Table 8.
    // From 20 mm up r = 3.5φ for grade B500B.
    private static readonly Dictionary<int, int> SchedulingRadius = new()
    {
        [6] = 12, [8] = 16, [10] = 20, [12] = 24, [16] = 32,
        [20] = 70, [25] = 87, [32] = 112, [40] = 140, [50] = 175,
    };

    /// <inheritdoc />
    public override RebarStandardKind Kind => RebarStandardKind.BS;

    /// <inheritdoc />
    public override string Name => "BS 8666:2020";

    /// <summary>Unit weights, BS 4449 / BS 8666:2020 Table 1 (kg/m).</summary>
    public override IReadOnlyDictionary<int, double> UnitWeights { get; } = new Dictionary<int, double>
    {
        [6] = 0.222, [8] = 0.395, [10] = 0.616, [12] = 0.888, [16] = 1.579,
        [20] = 2.466, [25] = 3.854, [32] = 6.313, [40] = 9.864, [50] = 15.413,
    };

    /// <inheritdoc />
    public override IReadOnlyList<ShapeEntry> Shapes { get; } =
    [
        Shape("00", "00", "A", "A", "Straight bar — no bends"),
        Shape("11", "11", "A,B", "A + B - 0.5r - φ/2  (BS Annex B, 90° bend)", "One end 90° bend (L-bar)"),
        Shape("12", "12", "A,B", "A + B - 0.5r - φ/2", "One end 90° bend — long/short leg variation"),
        Shape("13", "13", "A,B,C", "A + B + C - 2(0.5r + φ/2)", "Two 90° bends — same direction (Z-bar)"),
        Shape("14", "14", "A,B,C", "A + B + C - 2(0.5r + φ/2)", "Two 90° bends — opposite direction (S-bar)"),
        Shape("15", "15", "A,B,C,D", "A + B + C + D - 3(0.5r + φ/2)", "Three 90° bends"),
        Shape("21", "21", "A,B", "A + B  (U-bar, semi-circular bend: add πr)", "U-bar / hairpin — 180° bend"),
        Shape("31", "31", "A", "A + 2(4φ)  (hooks each end per BS 8666 Cl.10)", "Straight with standard hooks both ends"),
        Shape("32", "32", "A,B", "A + B + 4φ  (one hook end)", "L-bar with hook one end"),
        Shape("41", "41", "A,B,C", "2A + B + C - 3(0.5r + φ/2)", "Cranked bar — 45° crank"),
        Shape("51", "51", "A,B", "2(A + B) - 3(0.5r + φ/2) + hooks\n  hooks = 2×(10φ) per BS 8666:2020 Cl.10.5", "Closed rectangular link / stirrup"),
        Shape("60", "60", "D", "π(D + φ) + 20φ  (lap included)", "Circular ring"),
        Shape("77", "77", "A,B", "C = √(A² + B²)  then L = nC per pitch", "Helical bar"),
    ];

    /// <inheritdoc />
    public override IReadOnlyCollection<string> CommonShapes { get; } = ["00", "11", "51", "21", "41"];

    /// <summary>The scheduling radius r for <paramref name="diameterMm"/>; sizes not in Table 8 use 3.5φ.</summary>
    public static int RadiusMm(int diameterMm) =>
        SchedulingRadius.TryGetValue(diameterMm, out var r) ? r : (int)(3.5 * diameterMm);

    /// <summary>
    /// Minimum bend DIAMETER (2r) per BS 8666:2020 Table 8; links up to 16 mm may use 3φ (Cl. 10).
    /// Sizes not in the table: 7φ from 20 mm up, else 4φ.
    /// </summary>
    public override int BendDiameterMm(int diameterMm, bool isLink = false)
    {
        if (isLink && diameterMm <= 16)
        {
            return 3 * diameterMm;
        }

        if (SchedulingRadius.TryGetValue(diameterMm, out var r))
        {
            return 2 * r;
        }

        return diameterMm >= 20 ? 7 * diameterMm : 4 * diameterMm;
    }

    /// <summary>
    /// BS 8666:2020 Annex B: d = (r + φ/2)(tan(a/2) − a/2), where a = π − bend angle is the
    /// angle the bar turns through. A 180° "bend" turns nothing here and deducts 0.
    /// </summary>
    public override int BendDeductionPerBendMm(int diameterMm, int angleDegrees)
    {
        var r = RadiusMm(diameterMm);
        var outer = Math.PI - (angleDegrees * Math.PI / 180.0);
        var deduction = (r + (diameterMm / 2.0)) * (Math.Tan(outer / 2.0) - (outer / 2.0));
        return Math.Max(0, (int)Math.Round(deduction));
    }

    /// <inheritdoc />
    public override string CuttingLengthFormula(string shapeCode, IReadOnlyDictionary<string, int> dimensions, int diameterMm)
    {
        ArgumentNullException.ThrowIfNull(dimensions);
        var phi = diameterMm;
        var r = RadiusMm(diameterMm);

        // Python's round() rounds halves to even, as Math.Round does: kept for identical sheets.
        var ded = (int)Math.Round((0.5 * r) + (phi / 2.0));
        string A = Dim(dimensions, "A"), B = Dim(dimensions, "B"), C = Dim(dimensions, "C"), D = Dim(dimensions, "D");
        switch (shapeCode)
        {
            case "00":
                return $"L = A = {A} mm  (Straight, no deduction)";
            case "11" or "12":
                return $"L = A + B - (0.5r + φ/2)  [BS 8666:2020 Annex B]\n"
                     + $"  r = {N(r)} mm  (scheduling radius, Table 8)\n"
                     + $"  deduction = 0.5×{N(r)} + {N(phi)}/2 = {N(ded)} mm\n"
                     + $"  L = {A} + {B} - {N(ded)} mm";
            case "13" or "14":
                return $"L = A + B + C - 2×(0.5r + φ/2)  [BS 8666:2020 Annex B]\n"
                     + $"  r = {N(r)} mm, deduction per bend = {N(ded)} mm\n"
                     + $"  L = {A} + {B} + {C} - {N(2 * ded)} mm";
            case "51":
                return $"L = 2(A + B) - 3×(0.5r + φ/2) + 2×hook\n"
                     + $"  r = {N(r)} mm, bend deduction = {N(ded)} mm\n"
                     + $"  hook = 10φ = {N(10 * phi)} mm per BS 8666:2020 Cl.10.5\n"
                     + $"  L = 2({A}+{B}) - {N(3 * ded)} + {N(20 * phi)} mm";
            case "60":
                return $"L = π(D + φ) + lap\n  = 3.1416 × ({D} + {N(phi)}) + {N(20 * phi)} mm";
            default:
                return $"L = per BS 8666:2020 shape {shapeCode}  (dims: {DimsText(dimensions)})";
        }
    }
}
