using AnonGee.Features.Essentials.BulkTools;

namespace AnonGee.Features.Essentials.Tests;

public class BulkTargetPickerTests
{
    [Fact]
    public void Starts_with_views_sheets_and_types_until_the_user_has_history()
    {
        var options = BulkTargetPicker.Rank(new Dictionary<string, int>(), BulkTargetInfo.All);

        Assert.Equal([BulkTarget.Views, BulkTarget.Sheets, BulkTarget.FamilyTypes], options.Take(3).Select(o => o.Info.Target));
        Assert.All(options.Take(3), o => Assert.Equal("Most used", o.Group));
        Assert.Equal(BulkTargetInfo.All.Count, options.Count);
        Assert.Equal(options.Count, options.Select(o => o.Info.Target).Distinct().Count());
    }

    [Fact]
    public void Puts_the_most_used_types_first()
    {
        var uses = new Dictionary<string, int> { ["LineStyles"] = 5, ["Materials"] = 2 };

        var options = BulkTargetPicker.Rank(uses, BulkTargetInfo.All);

        Assert.Equal([BulkTarget.LineStyles, BulkTarget.Materials, BulkTarget.Views], options.Take(3).Select(o => o.Info.Target));
        Assert.Equal("All types", options[3].Group);
    }

    [Fact]
    public void Remembers_use_for_the_next_window()
    {
        var settings = new MemorySettings();
        new BulkTargetPicker(settings).RecordUse(BulkTarget.Grids);

        Assert.Equal(BulkTarget.Grids, new BulkTargetPicker(settings).Options[0].Info.Target);
    }
}
