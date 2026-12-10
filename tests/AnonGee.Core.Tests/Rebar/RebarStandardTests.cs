using AnonGee.Core.Rebar;

namespace AnonGee.Core.Tests.Rebar;

public sealed class RebarStandardTests
{
    private static readonly Dictionary<string, int> NoDims = [];

    [Theory]
    [InlineData(12, 90, 6)]
    [InlineData(20, 90, 17)]
    [InlineData(25, 135, 2)]
    [InlineData(10, 45, 31)]
    [InlineData(16, 30, 97)]
    [InlineData(14, 90, 12)] // 14 mm is not in Table 8: r = 3.5φ
    [InlineData(12, 180, 0)]
    public void BS_bend_deduction_follows_annex_B(int diameter, int angle, int expected) =>
        Assert.Equal(expected, RebarStandards.BS.BendDeductionPerBendMm(diameter, angle));

    [Theory]
    [InlineData(12, false, 48)]
    [InlineData(20, false, 140)]
    [InlineData(14, false, 56)]
    [InlineData(22, false, 154)]
    [InlineData(50, false, 350)]
    [InlineData(12, true, 36)]
    public void BS_bend_diameter_is_twice_the_scheduling_radius(int diameter, bool isLink, int expected) =>
        Assert.Equal(expected, RebarStandards.BS.BendDiameterMm(diameter, isLink));

    [Theory]
    [InlineData(25, false, 100)]
    [InlineData(32, false, 224)]
    [InlineData(32, true, 128)]
    public void IS_bend_diameter_is_4_or_7_phi(int diameter, bool isLink, int expected) =>
        Assert.Equal(expected, RebarStandards.IS.BendDiameterMm(diameter, isLink));

    [Theory]
    [InlineData(20, false, 120)]
    [InlineData(32, false, 256)]
    [InlineData(40, false, 400)]
    [InlineData(12, true, 48)]
    [InlineData(20, true, 120)]
    [InlineData(28, true, 224)]
    public void ACI_bend_diameter_follows_table_25_3_1(int diameter, bool isLink, int expected) =>
        Assert.Equal(expected, RebarStandards.ACI.BendDiameterMm(diameter, isLink));

    [Fact]
    public void IS_and_ACI_bend_deductions_are_multiples_of_phi()
    {
        Assert.Equal(36, RebarStandards.IS.BendDeductionPerBendMm(12, 135));
        Assert.Equal(24, RebarStandards.IS.BendDeductionPerBendMm(12, 60)); // unlisted angle counts as 90°
        Assert.Equal(0, RebarStandards.ACI.BendDeductionPerBendMm(12, 180));
        Assert.Equal(24, RebarStandards.ACI.BendDeductionPerBendMm(12, 135));
    }

    [Fact]
    public void Unit_weight_falls_back_to_steel_density_for_unlisted_sizes()
    {
        Assert.Equal(0.888, RebarStandards.IS.UnitWeightKgPerM(12));
        Assert.Equal(0.616, RebarStandards.BS.UnitWeightKgPerM(10));
        Assert.Equal(1.208, RebarStandards.IS.UnitWeightKgPerM(14)); // π/4 · 0.014² · 7850
        Assert.Equal(1.208, RebarStandards.ACI.UnitWeightKgPerM(14));
    }

    [Fact]
    public void BS_stirrup_formula_matches_the_python_tool() =>
        Assert.Equal(
            "L = 2(A + B) - 3×(0.5r + φ/2) + 2×hook\n  r = 20 mm, bend deduction = 15 mm\n  hook = 10φ = 100 mm per BS 8666:2020 Cl.10.5\n  L = 2(300+500) - 45 + 200 mm",
            RebarStandards.BS.CuttingLengthFormula("51", new Dictionary<string, int> { ["A"] = 300, ["B"] = 500 }, 10));

    [Fact]
    public void Formulas_print_missing_dimensions_as_their_letter()
    {
        Assert.Equal(
            "L = A + B - 2*phi  [IS 2502:2019 Shape 2 — one 90 deg bend]\n  phi = 12 mm  |  deduction = 2*12 = 24 mm\n  L = 350 + B - 24 mm",
            RebarStandards.IS.CuttingLengthFormula("11", new Dictionary<string, int> { ["A"] = 350 }, 12));
        Assert.Equal("L = A = A mm  (Straight, no deduction)", RebarStandards.ACI.CuttingLengthFormula("S", NoDims, 10));
    }

    [Fact]
    public void Unknown_codes_list_the_dimensions() =>
        Assert.Equal(
            "L = per BS 8666:2020 shape 99  (dims: {'A': 1, 'B': 2})",
            RebarStandards.BS.CuttingLengthFormula("99", new Dictionary<string, int> { ["B"] = 2, ["A"] = 1 }, 10));

    [Fact]
    public void Standards_are_found_by_kind()
    {
        Assert.Equal(3, RebarStandards.All.Count);
        Assert.Equal("ACI", RebarStandards.Get(RebarStandardKind.ACI).ShortName);
        Assert.Equal("BS 8666:2020", RebarStandards.Get(RebarStandardKind.BS).Name);
    }
}
