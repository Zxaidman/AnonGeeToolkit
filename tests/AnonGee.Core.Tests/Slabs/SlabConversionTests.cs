using AnonGee.Core.Slabs;
using AnonGee.Core.Units;

namespace AnonGee.Core.Tests.Slabs;

public sealed class SlabConversionTests
{
    private static readonly SlabTypeInfo Source = new(1, "FLR_200 RCC", "sig-200", Length.MmToFeet(200));

    [Theory]
    [InlineData("FLR_200 RCC", "FND_200 RCC")]
    [InlineData("flr_200 RCC", "FND_200 RCC")]
    [InlineData("SLAB_ 150", "FND_150")]
    [InlineData("Generic 300mm", "FND_Generic 300mm")]
    public void Convention_strips_the_first_prefix_and_adds_the_new_one(string source, string expected) =>
        Assert.Equal(expected, SlabTypeResolver.ConventionalName(source, new SlabConvertSettings().FloorToFoundation));

    [Fact]
    public void Convention_strips_suffixes_too()
    {
        var rule = new TypeNameRule { StripSuffixes = ["-FLR"], Suffix = "-FND" };

        Assert.Equal("200 RCC-FND", SlabTypeResolver.ConventionalName("200 RCC-flr", rule));
    }

    [Fact]
    public void Same_mode_reuses_a_type_with_the_same_name_ignoring_case_and_spaces()
    {
        SlabTypeInfo[] candidates = [new(7, "Other", null, 1), new(8, " flr_200 rcc ", null, 1)];

        var result = SlabTypeResolver.Resolve(Source, SlabKind.Floor, candidates, new SlabConvertSettings());

        Assert.Equal(TypeResolutionKind.Existing, result.Kind);
        Assert.Equal(8, result.TypeId);
        Assert.Equal("name match", result.Note);
    }

    [Fact]
    public void Same_mode_creates_rather_than_matching_by_thickness()
    {
        SlabTypeInfo[] candidates = [new(7, "Foundation 200", "sig-200", Length.MmToFeet(200))];

        var result = SlabTypeResolver.Resolve(Source, SlabKind.Floor, candidates, new SlabConvertSettings());

        Assert.Equal(TypeResolutionKind.Create, result.Kind);
        Assert.Equal("FLR_200 RCC", result.TargetName);
    }

    [Fact]
    public void Blocked_when_the_target_category_has_no_type_to_seed_from()
    {
        var result = SlabTypeResolver.Resolve(Source, SlabKind.Floor, [], new SlabConvertSettings());

        Assert.Equal(TypeResolutionKind.Blocked, result.Kind);
        Assert.Contains("Foundation Slab", result.Note, StringComparison.Ordinal);
    }

    [Fact]
    public void Blocked_when_creation_is_disabled()
    {
        SlabTypeInfo[] candidates = [new(7, "Other", null, 1)];

        var result = SlabTypeResolver.Resolve(Source, SlabKind.Floor, candidates, new SlabConvertSettings { CreateMissingTypes = false });

        Assert.Equal(TypeResolutionKind.Blocked, result.Kind);
        Assert.Equal("no type named 'FLR_200 RCC' and creation disabled", result.Note);
    }

    [Fact]
    public void Convention_mode_prefers_name_then_layers_then_thickness()
    {
        var settings = new SlabConvertSettings { TypeNameMode = TypeNameMode.Convention };
        SlabTypeInfo[] layersAndThickness =
        [
            new(7, "A", "other", Length.MmToFeet(200.3)),
            new(8, "B", "sig-200", Length.MmToFeet(250)),
        ];
        SlabTypeInfo[] thicknessOnly =
        [
            new(7, "A", "other", Length.MmToFeet(200.4)),
            new(9, "C", "other", Length.MmToFeet(200.1)),
            new(10, "D", "other", Length.MmToFeet(201)),
        ];

        var named = SlabTypeResolver.Resolve(Source, SlabKind.Floor, [.. layersAndThickness, new(11, "fnd_200 rcc", null, 0)], settings);
        var layers = SlabTypeResolver.Resolve(Source, SlabKind.Floor, layersAndThickness, settings);
        var thickness = SlabTypeResolver.Resolve(Source, SlabKind.Floor, thicknessOnly, settings);
        var strict = SlabTypeResolver.Resolve(Source, SlabKind.Floor, thicknessOnly, new SlabConvertSettings { TypeNameMode = TypeNameMode.Convention, RequireIdenticalLayers = true });

        Assert.Equal(11, named.TypeId);
        Assert.Equal(8, layers.TypeId);
        Assert.Equal("identical layers", layers.Note);
        Assert.Equal(9, thickness.TypeId);
        Assert.Equal("thickness match (200.0 mm)", thickness.Note);
        Assert.Equal(TypeResolutionKind.Create, strict.Kind);
        Assert.Equal("FND_200 RCC", strict.TargetName);
    }

    [Fact]
    public void Unique_name_counts_up_from_two()
    {
        Assert.Equal("A", SlabTypeResolver.UniqueName("A", ["B"]));
        Assert.Equal("A 3", SlabTypeResolver.UniqueName("A", ["a ", "A 2"]));
    }

    [Fact]
    public void Identical_geometry_is_not_flagged()
    {
        var measure = new SlabMeasure(100, 50, 0, 1);

        var (text, flagged) = GeometryDelta.Compare(measure, measure);

        Assert.False(flagged);
        Assert.Equal("area 0.0000 m2 / vol 0.0000 m3 / z 0.00 mm", text);
    }

    [Fact]
    public void A_z_shift_or_area_change_is_flagged()
    {
        var before = new SlabMeasure(100, 50, 0, 1);

        Assert.True(GeometryDelta.Compare(before, before with { MinZ = Length.MmToFeet(1), MaxZ = 1 + Length.MmToFeet(1) }).Flagged);
        Assert.True(GeometryDelta.Compare(before, before with { AreaSqft = 100.2 }).Flagged);
        Assert.False(GeometryDelta.Compare(before, before with { AreaSqft = 100.05 }).Flagged);
    }

    [Fact]
    public void Plan_rows_show_their_state()
    {
        var ok = new SlabConversionPlan(12, SlabKind.Floor, "A", "A", [], [], ["name match"]);
        var lossy = ok with { Warnings = ["2 tag(s) will be lost"] };
        var blocked = ok with { Blockers = ["inside an assembly"], Warnings = ["2 tag(s) will be lost"] };

        Assert.Equal("[ok] 12  Floor 'A' → 'A'", ok.Label);
        Assert.Equal("name match", ok.Detail);
        Assert.StartsWith("[!]", lossy.Label, StringComparison.Ordinal);
        Assert.True(blocked.IsBlocked);
        Assert.Equal("inside an assembly; 2 tag(s) will be lost", blocked.Detail);
    }

    [Fact]
    public void Kinds_convert_to_each_other()
    {
        Assert.Equal(SlabKind.Foundation, SlabKind.Floor.Opposite());
        Assert.Equal(SlabKind.Floor, SlabKind.Foundation.Opposite());
        Assert.Equal("Foundation Slab", SlabKind.Foundation.DisplayName());
    }
}
