using AnonGee.Core.Levels;
using AnonGee.Core.Settings;

namespace AnonGee.Core.Tests.Levels;

// Ported from tests/test_autolevel.py (StackViewTests, SettingsTests).

public sealed class StackCameraTests
{
    private const double Usable = 300.0;
    private const double Height = Usable + StackCamera.TopPad + StackCamera.BottomPad;
    private static readonly double[] Storeys = [0.0, 3000.0, 6000.0, 9000.0, 12000.0, 15000.0];

    private readonly StackCamera _view = new();

    [Fact]
    public void It_starts_fitted_to_the_whole_stack()
    {
        Assert.Equal(StackCamera.ZoomMin, _view.Zoom);
        Assert.Equal(new ElevationWindow(0.0, 15000.0), _view.Window(Storeys));
    }

    [Fact]
    public void A_lone_level_still_gets_something_to_span()
    {
        var window = _view.Window([4200.0])!.Value;
        Assert.True(window.Low < 4200.0);
        Assert.True(window.High > 4200.0);
    }

    [Fact]
    public void An_empty_stack_has_no_window()
    {
        Assert.Null(_view.Window([]));
        Assert.Null(StackCamera.Bounds([]));
    }

    [Fact]
    public void Pixels_and_elevations_are_inverses()
    {
        var window = _view.Window(Storeys)!.Value;
        foreach (var elevation in Storeys.Append(4321.0).Append(-500.0))
        {
            var y = StackCamera.YAt(elevation, window, Usable);
            Assert.Equal(elevation, StackCamera.ElevationAt(y, window, Usable), 6);
        }
    }

    [Fact]
    public void Higher_levels_are_drawn_further_up()
    {
        var window = _view.Window(Storeys)!.Value;
        var ys = Storeys.Select(e => StackCamera.YAt(e, window, Usable)).ToList();
        Assert.Equal(ys.OrderByDescending(y => y), ys);
    }

    [Fact]
    public void Zooming_pins_the_elevation_under_the_cursor()
    {
        foreach (var cursor in new[] { StackCamera.TopPad, 80.0, 160.0, Usable })
        {
            foreach (var factor in new[] { StackCamera.ZoomStep, 1.0 / StackCamera.ZoomStep })
            {
                var view = new StackCamera { Zoom = 3.0 };
                view.Window(Storeys); // settle the centre
                var before = StackCamera.ElevationAt(cursor, view.Window(Storeys)!.Value, Usable);
                view.ZoomAbout(cursor, factor, Storeys, Usable);
                var after = StackCamera.ElevationAt(cursor, view.Window(Storeys)!.Value, Usable);
                Assert.Equal(before, after, 5);
            }
        }
    }

    [Fact]
    public void Zoom_is_bounded_both_ways()
    {
        for (var i = 0; i < 40; i++)
        {
            _view.ZoomAbout(100.0, StackCamera.ZoomStep, Storeys, Usable);
        }

        Assert.Equal(StackCamera.ZoomMax, _view.Zoom);
        Assert.False(_view.ZoomAbout(100.0, StackCamera.ZoomStep, Storeys, Usable));
        for (var i = 0; i < 40; i++)
        {
            _view.ZoomAbout(100.0, 1.0 / StackCamera.ZoomStep, Storeys, Usable);
        }

        Assert.Equal(StackCamera.ZoomMin, _view.Zoom);
        Assert.False(_view.ZoomAbout(100.0, 1.0 / StackCamera.ZoomStep, Storeys, Usable));
    }

    [Fact]
    public void Zoomed_in_you_see_less_of_the_building()
    {
        var full = _view.Window(Storeys)!.Value;
        _view.Zoom = 3.0;
        Assert.Equal(full.Span / 3.0, _view.Window(Storeys)!.Value.Span, 6);
    }

    [Fact]
    public void Panning_follows_the_hand()
    {
        _view.Zoom = 4.0;
        var window = _view.Window(Storeys)!.Value;
        var before = StackCamera.YAt(6000.0, window, Usable);
        _view.PanPixels(30.0, window, Usable);
        Assert.True(StackCamera.YAt(6000.0, _view.Window(Storeys)!.Value, Usable) > before);
    }

    [Fact]
    public void Panning_cannot_leave_the_building()
    {
        _view.Zoom = 4.0;
        _view.PanPixels(100000.0, _view.Window(Storeys)!.Value, Usable);
        var window = _view.Window(Storeys)!.Value;
        Assert.True(window.Low >= -0.001);
        Assert.True(window.High <= 15000.001);
    }

    [Fact]
    public void There_is_nothing_to_pan_when_everything_fits()
    {
        _view.PanPixels(200.0, _view.Window(Storeys)!.Value, Usable);
        Assert.Equal(new ElevationWindow(0.0, 15000.0), _view.Window(Storeys));
    }

    [Fact]
    public void Fit_undoes_zoom_and_pan()
    {
        _view.Zoom = 6.0;
        _view.CenterMm = 12000.0;
        _view.Fit();
        Assert.Equal(StackCamera.ZoomMin, _view.Zoom);
        Assert.Equal(new ElevationWindow(0.0, 15000.0), _view.Window(Storeys));
    }

    [Fact]
    public void Offscreen_levels_are_not_drawn()
    {
        Assert.True(StackCamera.Visible(50.0, Height));
        Assert.False(StackCamera.Visible(-500.0, Height));
        Assert.False(StackCamera.Visible(Height + 500.0, Height));
    }

    [Fact]
    public void Hit_testing_picks_the_nearest_level_in_range()
    {
        (string, double)[] hits = [("a", 20.0), ("b", 40.0), ("c", 200.0)];
        Assert.Equal("b", StackCamera.Nearest(hits, 41.0));
        Assert.Equal("a", StackCamera.Nearest(hits, 23.0));
        Assert.Null(StackCamera.Nearest(hits, 120.0));
        Assert.Null(StackCamera.Nearest<string>([], 40.0));
    }

    [Fact]
    public void Snapping_rounds_a_dragged_elevation()
    {
        Assert.Equal(3475.0, StackCamera.Snap(3487.0, 25.0), 6);
        Assert.Equal(3500.0, StackCamera.Snap(3487.0, 100.0), 6);
        Assert.Equal(3487.0, StackCamera.Snap(3487.0, 0), 6);
        Assert.Equal(-1200.0, StackCamera.Snap(-1204.0, 10.0), 6);
    }
}

public sealed class AutoLevelSettingsTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "anongee-autolevel-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void Defaults_come_back_when_nothing_is_saved()
    {
        var loaded = new JsonSettingsStore(_folder).Load<AutoLevelSettings>(AutoLevelSettings.Key);
        Assert.Equal("Level {n}", loaded.Template);
        Assert.Equal("3000", loaded.StoreyHeightMm);
        Assert.Equal(2, loaded.SnapIndex);
        Assert.True(loaded.RequireEvidence);
        Assert.Empty(loaded.ViewTypeNames);
    }

    [Fact]
    public void A_round_trip_keeps_the_values()
    {
        var store = new JsonSettingsStore(_folder);
        store.Save(AutoLevelSettings.Key, new AutoLevelSettings
        {
            Template = "FL {nn}",
            StoreyHeightMm = "3300",
            PushAbove = true,
            ViewTypeNames = ["Structural Plan  ·  StructuralPlan"],
        });
        var loaded = store.Load<AutoLevelSettings>(AutoLevelSettings.Key);
        Assert.Equal("FL {nn}", loaded.Template);
        Assert.Equal("3300", loaded.StoreyHeightMm);
        Assert.True(loaded.PushAbove);
        Assert.Equal(["Structural Plan  ·  StructuralPlan"], loaded.ViewTypeNames);
    }

    [Fact]
    public void No_model_specific_identifier_is_stored()
    {
        // Ids mean nothing in the next project; names do.
        foreach (var property in typeof(AutoLevelSettings).GetProperties())
        {
            Assert.False(property.Name.EndsWith("Id", StringComparison.Ordinal), property.Name);
            Assert.False(property.Name.EndsWith("Ids", StringComparison.Ordinal), property.Name);
        }
    }
}
