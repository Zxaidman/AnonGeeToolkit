using AnonGee.Core.Rebar;

namespace AnonGee.Core.Tests.Rebar;

public sealed class ShapeResolverTests
{
    // Expected codes were produced by the pyRevit tool's shape_resolver.py for IS, BS and ACI.
    [Theory]
    [InlineData("M_Rebar Shape 12", "11", "12", "12")]
    [InlineData("M_00", "00", "00", "S")]
    [InlineData("Rebar Shape 56", "51", "56", "56")]
    [InlineData("M_Rebar Shape 63", "63", "63", "63")]
    [InlineData("M_T1", "01", "01", "01")]
    [InlineData("Custom", "Custom", "Custom", "Custom")]
    [InlineData("M_Rebar Shape 14a", "41", "14", "C")]
    [InlineData("51", "51", "51", "T")]
    public void Resolves_like_the_python_tool(string name, string isCode, string bsCode, string aciCode)
    {
        Assert.Equal(isCode, ShapeResolver.Resolve(name, RebarStandards.IS).Code);
        Assert.Equal(bsCode, ShapeResolver.Resolve(name, RebarStandards.BS).Code);
        Assert.Equal(aciCode, ShapeResolver.Resolve(name, RebarStandards.ACI).Code);
    }

    [Fact]
    public void Table_match_carries_description_and_formula()
    {
        var shape = ShapeResolver.Resolve("Rebar Shape 56", RebarStandards.IS);
        Assert.Equal("Rectangular closed stirrup (alt) — IS 2502 Shape 37", shape.Description);
        Assert.StartsWith("2*(A+B) + 20*phi", shape.Formula, StringComparison.Ordinal);
    }

    [Fact]
    public void Universal_fallback_describes_revit_shapes()
    {
        var shape = ShapeResolver.Resolve("M_Rebar Shape 63", RebarStandards.IS);
        Assert.Equal("Triangular link", shape.Description);
        Assert.Equal("L = per shape 63 — verify dimensions A/B/C/D in model", shape.Formula);
        Assert.Equal("Shape 93 — refer to Revit shape library", ShapeResolver.Resolve("M_Rebar Shape 93", RebarStandards.IS).Description);
    }

    [Fact]
    public void Blank_name_is_unknown() =>
        Assert.Equal("Unknown", ShapeResolver.Resolve("  ", RebarStandards.IS).Code);

    [Fact]
    public void Override_map_wins()
    {
        var overrides = new Dictionary<string, string> { ["M_Rebar Shape 12"] = "31" };
        var shape = ShapeResolver.Resolve("m_rebar shape 12", RebarStandards.IS, overrides);
        Assert.Equal("31", shape.Code);
        Assert.Equal("U-bar / hairpin — IS 2502 Shape 5", shape.Description);
    }

    [Theory]
    [InlineData("M_Rebar Shape 51", "51")]
    [InlineData("Rebar_Shape_T1", "t1")]
    [InlineData("M_Bar-12 (A)", "bar12a")]
    public void Normalises_names(string name, string expected) =>
        Assert.Equal(expected, ShapeResolver.Normalise(name));

    [Theory]
    [InlineData("00", 12, 0)]
    [InlineData("11", 12, 24)]
    [InlineData("51", 12, 120)] // two 90° (2φ each) + two 135° (3φ each)
    [InlineData("77", 12, 0)]
    [InlineData("9901", 12, 0)]
    [InlineData("L", 12, 48)] // letter codes take the default two 90° bends
    public void Estimates_IS_bend_deduction(string code, int diameter, int expected) =>
        Assert.Equal(expected, BendDeduction.EstimateMm(code, diameter, RebarStandards.IS));
}
