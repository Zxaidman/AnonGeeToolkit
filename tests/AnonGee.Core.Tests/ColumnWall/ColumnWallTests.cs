using AnonGee.Core.ColumnWall;
using AnonGee.Core.Geometry2D;
using AnonGee.Core.Slabs;
using AnonGee.Core.Units;

namespace AnonGee.Core.Tests.ColumnWall;

public sealed class ColumnWallGeometryTests
{
    private static double Ft(double mm) => Length.MmToFeet(mm);

    [Fact]
    public void Column_becomes_a_wall_along_its_long_side()
    {
        var section = new PlanSection(new Point2(10, 5), Ft(1500), Ft(300), 0);

        var wall = ColumnWallGeometry.WallFrom(section);

        Assert.Equal(Ft(300), wall.Thickness, 9);
        Assert.Equal(Ft(1500), wall.Length, 9);
        Assert.Equal(10 - Ft(750), wall.Start.X, 9);
        Assert.Equal(10 + Ft(750), wall.End.X, 9);
        Assert.Equal(5, wall.Start.Y, 9);
    }

    [Fact]
    public void Column_with_long_side_across_its_angle_runs_the_wall_across()
    {
        // Width 300 along 30°, depth 1500 across: the wall runs along 120°.
        var angle = Angle.DegreesToRadians(30);
        var section = new PlanSection(Point2.Zero, Ft(300), Ft(1500), angle);

        var wall = ColumnWallGeometry.WallFrom(section);
        var direction = wall.End - wall.Start;

        Assert.Equal(Ft(300), wall.Thickness, 9);
        Assert.Equal(Angle.DegreesToRadians(120), Math.Atan2(direction.Y, direction.X), 9);
    }

    [Fact]
    public void Wall_and_section_round_trip()
    {
        var wall = new WallLine(new Point2(1, 2), new Point2(4, 6), Ft(250));

        var back = ColumnWallGeometry.WallFrom(ColumnWallGeometry.SectionFrom(wall));

        Assert.Equal(wall.Start.X, back.Start.X, 9);
        Assert.Equal(wall.Start.Y, back.Start.Y, 9);
        Assert.Equal(wall.End.X, back.End.X, 9);
        Assert.Equal(wall.End.Y, back.End.Y, 9);
        Assert.Equal(wall.Thickness, back.Thickness, 9);
    }

    [Fact]
    public void Zero_length_wall_is_refused()
    {
        Assert.Throws<ArgumentException>(() => ColumnWallGeometry.SectionFrom(new WallLine(Point2.Zero, Point2.Zero, 1)));
    }

    [Fact]
    public void Fitted_rectangle_gives_the_section_centre()
    {
        var points = new[] { new Point2(2, 3), new Point2(6, 3), new Point2(6, 4), new Point2(2, 4) };

        var section = ColumnWallGeometry.SectionFrom(MinimumAreaRectangle.Of(points));

        Assert.Equal(4, section.Centre.X, 9);
        Assert.Equal(3.5, section.Centre.Y, 9);
        Assert.Equal(4, section.LongSide, 9);
        Assert.Equal(1, section.ShortSide, 9);
    }

    [Theory]
    [InlineData(10.0, true)] // a full box
    [InlineData(9.95, true)] // 0.5 % off: tessellation and fillets
    [InlineData(7.5, false)] // an L takes a quarter out
    [InlineData(7.854, false)] // a circle in its square
    public void Rectangular_prism_check(double volume, bool rectangular)
    {
        Assert.Equal(rectangular, ColumnWallGeometry.IsRectangularPrism(volume, sectionArea: 1.0, height: 10.0, tolerance: 0.01));
    }

    [Fact]
    public void Quarter_turn_is_detected_and_squares_never_need_one()
    {
        var expected = new PlanSection(Point2.Zero, 4, 1, 0);
        var turned = new PlanSection(Point2.Zero, 1, 4, 0);
        var square = new PlanSection(Point2.Zero, 2, 2, 0);

        Assert.True(ColumnWallGeometry.IsQuarterTurned(expected, turned, 1e-6));
        Assert.False(ColumnWallGeometry.IsQuarterTurned(expected, expected, 1e-6));
        Assert.False(ColumnWallGeometry.IsQuarterTurned(square, square with { Angle = 0.3 }, 1e-6));
    }

    [Fact]
    public void Compare_reports_centre_and_size_gaps()
    {
        var a = new PlanSection(Point2.Zero, 4, 1, 0);
        var b = new PlanSection(new Point2(0.3, 0.4), 1, 4.2, 1.2);

        var (centre, size) = ColumnWallGeometry.Compare(a, b);

        Assert.Equal(0.5, centre, 9);
        Assert.Equal(0.2, size, 9);
    }
}

public sealed class ColumnWallRulesTests
{
    private static double Ft(double mm) => Length.MmToFeet(mm);

    [Fact]
    public void Short_wall_qualifies_and_long_wall_does_not()
    {
        var settings = new ColumnWallSettings();

        Assert.Null(ColumnWallRules.WallBlocker(Ft(1200), Ft(300), settings));
        var why = ColumnWallRules.WallBlocker(Ft(3000), Ft(300), settings);

        Assert.NotNull(why);
        Assert.Contains("3000 mm long is 10 x", why, StringComparison.Ordinal);
    }

    [Fact]
    public void Ratio_limit_is_editable()
    {
        Assert.Null(ColumnWallRules.WallBlocker(Ft(3000), Ft(300), new ColumnWallSettings { MaxWallLengthRatio = 10 }));
    }

    [Fact]
    public void Column_filter_is_off_by_default()
    {
        var square = new PlanSection(Point2.Zero, Ft(400), Ft(400), 0);

        Assert.Null(ColumnWallRules.ColumnBlocker(square, new ColumnWallSettings()));
        Assert.NotNull(ColumnWallRules.ColumnBlocker(square, new ColumnWallSettings { MinColumnRatio = 4 }));
        Assert.Null(ColumnWallRules.ColumnBlocker(square with { Width = Ft(1600) }, new ColumnWallSettings { MinColumnRatio = 4 }));
    }

    [Fact]
    public void Plan_flags_and_label()
    {
        var ok = new ColumnWallPlan(7, ColumnWallKind.Column, "C 300x1500", "SW 300", [], [], ["12 params"]);
        var lossy = ok with { Warnings = ["analytical association lost"] };
        var blocked = ok with { Blockers = ["L-shaped"] };

        Assert.Equal("[ok] 7  Column 'C 300x1500' → Wall 'SW 300'", ok.Label);
        Assert.Equal("12 params", ok.Detail);
        Assert.Equal("[!]", lossy.Flag);
        Assert.True(blocked.IsBlocked);
        Assert.Equal("L-shaped", blocked.Detail);
    }
}

public sealed class ColumnWallTypesTests
{
    private static double Ft(double mm) => Length.MmToFeet(mm);

    [Fact]
    public void Name_pattern_fills_tokens_in_millimetres()
    {
        var name = ColumnWallTypes.FormatName("SW {t} {material}", Ft(300), null, null, "Concrete C40", "C 300x1500");

        Assert.Equal("SW 300 Concrete C40", name);
        Assert.Equal("C 1200x300", ColumnWallTypes.FormatName("C {b}x{h}", null, Ft(1200), Ft(300), null, null));
    }

    [Fact]
    public void Name_pattern_strips_characters_revit_refuses()
    {
        Assert.Equal("SW 300 old", ColumnWallTypes.FormatName("SW {t} [{source}]", Ft(300), null, null, null, "old"));
        Assert.Equal("Converted", ColumnWallTypes.FormatName("{material}", null, null, null, null, null));
    }

    [Fact]
    public void Existing_wall_type_of_the_same_thickness_and_material_is_reused()
    {
        var candidates = new[]
        {
            new WallTypeInfo(1, "Generic 300", Ft(300), "Masonry"),
            new WallTypeInfo(2, "RC 300", Ft(300), "Concrete C40"),
            new WallTypeInfo(3, "RC 250", Ft(250), "Concrete C40"),
        };

        var resolution = ColumnWallTypes.ResolveWall(Ft(300), "Concrete C40", "C 300x1500", candidates, new ColumnWallSettings());

        Assert.Equal(TypeResolutionKind.Existing, resolution.Kind);
        Assert.Equal(2, resolution.TypeId);
    }

    [Fact]
    public void Pattern_name_wins_among_same_size_types()
    {
        var candidates = new[]
        {
            new WallTypeInfo(1, "RC 300", Ft(300), null),
            new WallTypeInfo(2, "SW 300", Ft(300), null),
        };

        var resolution = ColumnWallTypes.ResolveWall(Ft(300), null, "x", candidates, new ColumnWallSettings());

        Assert.Equal(2, resolution.TypeId);
    }

    [Fact]
    public void Missing_wall_type_is_created_with_a_unique_name_or_blocked()
    {
        var candidates = new[] { new WallTypeInfo(1, "SW 300", Ft(250), null) };

        var create = ColumnWallTypes.ResolveWall(Ft(300), null, "x", candidates, new ColumnWallSettings());
        var blocked = ColumnWallTypes.ResolveWall(Ft(300), null, "x", candidates, new ColumnWallSettings { CreateMissingTypes = false });

        Assert.Equal(TypeResolutionKind.Create, create.Kind);
        Assert.Equal("SW 300 2", create.TargetName);
        Assert.Equal(TypeResolutionKind.Blocked, blocked.Kind);
    }

    [Fact]
    public void Material_mismatch_counts_only_when_asked()
    {
        var candidates = new[] { new WallTypeInfo(1, "RC 300", Ft(300), "Masonry") };

        Assert.Equal(TypeResolutionKind.Create, ColumnWallTypes.ResolveWall(Ft(300), "Concrete", "x", candidates, new ColumnWallSettings()).Kind);
        Assert.Equal(TypeResolutionKind.Existing, ColumnWallTypes.ResolveWall(Ft(300), "Concrete", "x", candidates, new ColumnWallSettings { MatchMaterial = false }).Kind);
    }

    [Fact]
    public void Column_type_fits_either_way_round()
    {
        var candidates = new[] { new ColumnTypeInfo(5, "300 x 1200", "Concrete-Rectangular-Column", Ft(300), Ft(1200), null) };

        var (straight, noTurn) = ColumnWallTypes.ResolveColumn(Ft(300), Ft(1200), null, "SW 300", candidates, new ColumnWallSettings());
        var (turned, quarter) = ColumnWallTypes.ResolveColumn(Ft(1200), Ft(300), null, "SW 300", candidates, new ColumnWallSettings());

        Assert.Equal(5, straight.TypeId);
        Assert.False(noTurn);
        Assert.Equal(5, turned.TypeId);
        Assert.True(quarter);
    }

    [Fact]
    public void Missing_column_type_is_named_from_the_pattern()
    {
        var (resolution, _) = ColumnWallTypes.ResolveColumn(Ft(1200), Ft(300), null, "SW 300", [], new ColumnWallSettings());

        Assert.Equal(TypeResolutionKind.Create, resolution.Kind);
        Assert.Equal("C 1200x300", resolution.TargetName);
    }
}

public sealed class GroupGuideTests
{
    private static readonly GroupGuideEntry Entry = new("Tower", @"C:\m\Tower.rvt", "Core A", "old-uid", "new-uid", "Column 1 → Wall 2", "view-uid");

    [Fact]
    public void Finished_swap_is_done()
    {
        var status = new GroupGuideStatus(Entry, OldStillThere: false, NewMissing: false, NewInGroup: true);

        Assert.True(status.IsDone);
        Assert.Equal("done", status.Todo);
    }

    [Fact]
    public void Old_member_left_behind_says_delete_not_remove()
    {
        var status = new GroupGuideStatus(Entry, OldStillThere: true, NewMissing: false, NewInGroup: true);

        Assert.False(status.IsDone);
        Assert.Contains("DELETE", status.Todo, StringComparison.Ordinal);
        Assert.Contains("Remove only takes it out", status.Todo, StringComparison.Ordinal);
    }

    [Fact]
    public void New_element_not_added_yet_says_add()
    {
        var status = new GroupGuideStatus(Entry, OldStillThere: false, NewMissing: false, NewInGroup: false);

        Assert.Contains("Add", status.Todo, StringComparison.Ordinal);
    }

    [Fact]
    public void Steps_name_the_group_and_warn_about_exclusions()
    {
        var steps = GroupGuideText.Steps("Core A", 5);

        Assert.Contains("'Core A', 5 element(s)", steps[0], StringComparison.Ordinal);
        Assert.Contains(steps, s => s.Contains("EXCLUDED", StringComparison.Ordinal));
    }
}
