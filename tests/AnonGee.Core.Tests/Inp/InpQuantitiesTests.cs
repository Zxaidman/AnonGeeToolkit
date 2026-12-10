using AnonGee.Core.Inp;

namespace AnonGee.Core.Tests.Inp;

/// <summary>FramewinToBIM's BOQ and its automatic concrete type pick.</summary>
public sealed class InpQuantitiesTests
{
    private static TakeOffItem Column(double volume) =>
        new(TakeOffKind.Column, "C1", "L1", 0, "300x600mm", "Concrete", 300, 600, 3, 0, 0, volume);

    [Fact]
    public void Column_formwork_is_its_four_sides()
    {
        Assert.Equal(5.4, Column(0.54).FormworkM2, 6);
    }

    [Fact]
    public void Beam_formwork_is_soffit_and_two_sides()
    {
        var beam = new TakeOffItem(TakeOffKind.Beam, "B1", "L1", 3, "t", "m", 230, 600, 5, 0, 0, 0.69);
        Assert.Equal((0.23 + 1.2) * 5, beam.FormworkM2, 6);
    }

    [Fact]
    public void The_bill_has_seven_lines_and_steel_is_estimated_from_volume()
    {
        var bill = InpQuantities.Bill([Column(1.0), Column(0.5)]);
        Assert.Equal(7, bill.Count);
        Assert.Equal(1.5, bill[0].Quantity);
        Assert.Equal(6000.0, bill[0].Amount);
        Assert.Equal(180.0, bill[6].Quantity);
    }

    [Fact]
    public void A_size_is_read_from_a_type_name()
    {
        Assert.Equal((300.0, 600.0), InpQuantities.SizeFromName("C 300 x 600mm"));
        Assert.Equal((null, null), InpQuantities.SizeFromName("Generic"));
    }

    [Fact]
    public void The_workbook_is_named_after_the_inp_file()
    {
        Assert.Equal("Tower_BOQ_20260102_030405.xlsx", InpQuantities.FileName(System.IO.Path.Combine("x", "Tower.inp"), new DateTime(2026, 1, 2, 3, 4, 5)));
    }

    [Fact]
    public void A_section_is_only_picked_when_it_is_concrete()
    {
        TypeFacts[] types =
        [
            new(1, "W Shapes", "W12X26", false, false),
            new(2, "M_Concrete-Rectangular-Column", "300 x 450mm", true, true),
            new(3, "Concrete Column", "Long name type", true, true),
        ];
        Assert.Equal(2, ConcreteScore.PickSection(types)!.Id);
        Assert.Null(ConcreteScore.PickSection([types[0]]));
    }

    [Fact]
    public void A_floor_is_always_picked_and_flagged_when_not_concrete()
    {
        var pick = ConcreteScore.PickFloor([new(1, string.Empty, "Generic 150mm", false, true)], out var concrete);
        Assert.Equal(1, pick!.Id);
        Assert.False(concrete);
        pick = ConcreteScore.PickFloor([new(1, string.Empty, "Generic 150mm", false, true), new(2, string.Empty, "RCC 125", false, false)], out concrete);
        Assert.Equal(2, pick!.Id);
        Assert.True(concrete);
    }

    [Fact]
    public void Concrete_words_are_found_in_any_case()
    {
        Assert.True(ConcreteScore.TextIsConcrete("M_Concrete-Rectangular"));
        Assert.True(ConcreteScore.TextIsConcrete(null, "RCC slab"));
        Assert.False(ConcreteScore.TextIsConcrete("Steel"));
    }
}
