using AnonGee.Core.Bulk;
using AnonGee.Features.Essentials.BulkTools;
using AnonGee.UI.Bulk;

namespace AnonGee.Features.Essentials.Tests;

public class BulkKindPickerTests
{
    private static BulkKindPicker Picker(MemorySettings settings, BulkCapabilities capability = BulkCapabilities.Rename) =>
        new(settings, BulkPickers.SettingsKey, BulkKinds.With(capability), BulkPickers.Defaults);

    [Fact]
    public void Starts_with_views_sheets_and_types_until_the_user_has_history()
    {
        var options = Picker(new MemorySettings()).Options;

        Assert.Equal([BulkKinds.Views, BulkKinds.Sheets, BulkKinds.FamilyTypes], options.Take(3).Select(o => o.Info.Key));
        Assert.All(options.Take(3), o => Assert.Equal(BulkKindPicker.FrequentGroup, o.Group));
        Assert.Equal(BulkKinds.With(BulkCapabilities.Rename).Count, options.Count);
    }

    [Fact]
    public void Remembers_use_for_the_next_window()
    {
        var settings = new MemorySettings();
        Picker(settings).RecordUse(BulkKinds.Grids);

        Assert.Equal(BulkKinds.Grids, Picker(settings).Options[0].Info.Key);
    }

    [Fact]
    public void Delete_never_offers_worksets() =>
        Assert.DoesNotContain(Picker(new MemorySettings(), BulkCapabilities.Delete).Options, o => o.Info.Key == BulkKinds.Worksets);

    [Fact]
    public void Selecting_an_unknown_key_keeps_the_selection()
    {
        var picker = Picker(new MemorySettings());
        var before = picker.Selected;

        picker.Select("Nope");

        Assert.Same(before, picker.Selected);
    }
}
