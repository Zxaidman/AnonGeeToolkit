using AnonGee.Core.Geometry3D;
using AnonGee.Core.SectionBoxes;
using AnonGee.Features.Views.SectionBox;
using AnonGee.UI.Status;

namespace AnonGee.Features.Views.Tests;

public class SectionBoxViewModelTests
{
    private static SectionBoxViewModel Create(FakeSectionBoxRepository repo, MemorySettings? settings = null, bool confirm = true) =>
        new(repo, new ConfirmDialogs(confirm), settings ?? new MemorySettings());

    [Fact]
    public async Task Opening_reads_the_selection_without_picking_and_previews_one_box()
    {
        var repo = new FakeSectionBoxRepository();
        var vm = Create(repo);

        await vm.InitialiseAsync();

        Assert.Equal((BoxSourceKind.Selection, false), Assert.Single(repo.Loads));
        Assert.Equal("2 elements", vm.Subtitle);
        var row = Assert.Single(vm.Preview);
        Assert.Equal("Box - 2 elements", row.Name);
        Assert.Equal("0°", row.Turn);
        Assert.True(vm.CreateCommand.CanExecute(null));
    }

    [Fact]
    public async Task Nothing_selected_explains_and_disables_create()
    {
        var repo = new FakeSectionBoxRepository { HasSelection = false };
        var vm = Create(repo);

        await vm.InitialiseAsync();

        Assert.Empty(vm.Preview);
        Assert.Contains("Use Revit selection", vm.Status.Text, StringComparison.Ordinal);
        Assert.False(vm.CreateCommand.CanExecute(null));

        await vm.LoadCommand.ExecuteAsync(null); // Use Selection may pick.
        Assert.Equal((BoxSourceKind.Selection, true), repo.Loads[^1]);
        Assert.Single(vm.Preview);
    }

    [Fact]
    public async Task One_each_for_rooms_skips_unplaced_rooms_and_says_so()
    {
        var repo = new FakeSectionBoxRepository();
        var vm = Create(repo);
        await vm.InitialiseAsync();

        vm.Output = BoxOutput.Callout;
        vm.Grouping = BoxGrouping.Each;
        vm.Source = BoxSourceKind.Rooms;
        await WaitIdle(vm);

        Assert.Equal(["Level 1 › Callout - 101 Kitchen", "Level 1 › Callout - 102 Bath"], vm.Preview.Select(r => r.Name));
        Assert.Contains("1 room without geometry", vm.Status.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Offsets_in_mm_and_other_units_change_the_size()
    {
        var vm = Create(new FakeSectionBoxRepository());
        await vm.InitialiseAsync();

        vm.SideOffset = "0";
        vm.VerticalOffset = "0";
        var tight = vm.Preview[0].Size;
        vm.SideOffset = "1 ft";

        Assert.NotEqual(tight, vm.Preview[0].Size);
        Assert.Equal(1, vm.Options()!.SideOffset, 9); // Feet.
    }

    [Fact]
    public async Task A_bad_offset_blocks_create_until_fixed()
    {
        var vm = Create(new FakeSectionBoxRepository());
        await vm.InitialiseAsync();

        vm.SideOffset = "abc";

        Assert.Equal(StatusKind.Error, vm.Status.Kind);
        Assert.False(vm.CreateCommand.CanExecute(null));

        vm.SideOffset = "200";
        Assert.NotEqual(StatusKind.Error, vm.Status.Kind);
        Assert.True(vm.CreateCommand.CanExecute(null));
    }

    [Fact]
    public async Task Create_sends_the_preview_and_remembers_the_choices()
    {
        var repo = new FakeSectionBoxRepository();
        var settings = new MemorySettings();
        var vm = Create(repo, settings);
        await vm.InitialiseAsync();
        vm.Output = BoxOutput.Section;
        vm.Facing = SectionFacing.West;
        vm.Cut = SectionCut.Middle;

        await vm.CreateCommand.ExecuteAsync(null);

        var request = Assert.Single(repo.Requests);
        Assert.Equal(SectionFacing.West, request.Options.Facing);
        Assert.Equal(SectionCut.Middle, request.Options.Cut);
        Assert.Equal("Section - 2 elements 2", Assert.Single(request.Boxes).Name); // The plain name is taken.
        Assert.Equal(StatusKind.Success, vm.Status.Kind);
        Assert.Equal(BoxOutput.Section, settings.Load<SectionBoxSettings>(SectionBoxSettings.Key).Output);

        // The name just made is taken now, so the preview moves on.
        Assert.Equal("Section - 2 elements 3", vm.Preview[0].Name);
    }

    [Fact]
    public async Task Callouts_go_into_every_ticked_view_that_shows_the_box()
    {
        var repo = new FakeSectionBoxRepository();
        var vm = Create(repo);
        await vm.InitialiseAsync();
        vm.Output = BoxOutput.Callout;

        Assert.Equal([7L], vm.Hosts.CheckedValues); // The active view starts ticked.

        vm.Hosts.SelectAllCommand.Execute(null);

        // Level 2 cuts above the 0-9 ft box, so only Level 1 and the section take it.
        Assert.Equal(["Level 1 › Callout - 2 elements", "Section A › Callout - 2 elements 2"], vm.Preview.Select(r => r.Name));

        await vm.CreateCommand.ExecuteAsync(null);

        var request = Assert.Single(repo.Requests);
        Assert.Equal([7L, 9L], request.Callouts!.Select(c => c.Host.Id));
    }

    [Fact]
    public async Task Callouts_need_a_ticked_view()
    {
        var repo = new FakeSectionBoxRepository { ActiveView = new ActiveViewInfo(99, "Sheet A101", ActiveViewKind.Other) };
        var vm = Create(repo);
        await vm.InitialiseAsync();
        vm.Output = BoxOutput.Callout;

        Assert.Empty(vm.Hosts.CheckedValues);
        Assert.Equal("Tick the views to draw in.", vm.PreviewText);
        Assert.False(vm.CreateCommand.CanExecute(null));
    }

    [Fact]
    public async Task Reusing_the_active_3D_view_needs_a_3D_view_and_one_box()
    {
        var repo = new FakeSectionBoxRepository { ActiveView = new ActiveViewInfo(3, "{3D}", ActiveViewKind.ThreeD) };
        var vm = Create(repo);
        await vm.InitialiseAsync();

        Assert.True(vm.CanReuseActive3D);
        vm.Grouping = BoxGrouping.Each;
        Assert.False(vm.CanReuseActive3D);
        vm.Grouping = BoxGrouping.Together;

        await vm.CreateCommand.ExecuteAsync(null);
        Assert.True(Assert.Single(repo.Requests).ReuseActive3D);
    }

    [Fact]
    public async Task Many_views_ask_first_and_a_no_changes_nothing()
    {
        var repo = new FakeSectionBoxRepository();
        repo.Elements.Clear();
        repo.Elements.AddRange(Enumerable.Range(1, SectionBoxViewModel.ConfirmAbove + 1).Select(i => FakeSectionBoxRepository.Square(i, $"E{i}", i * 10)));
        var vm = Create(repo, confirm: false);
        await vm.InitialiseAsync();
        vm.Grouping = BoxGrouping.Each;

        await vm.CreateCommand.ExecuteAsync(null);

        Assert.Empty(repo.Requests);
        Assert.Contains("Cancelled", vm.Status.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_model_switch_drops_the_selection()
    {
        var repo = new FakeSectionBoxRepository();
        var vm = Create(repo);
        await vm.InitialiseAsync();
        repo.ActiveModel = new("Other", @"C:\Other.rvt");

        await vm.CreateCommand.ExecuteAsync(null);

        Assert.Empty(vm.Preview);
        Assert.Contains("model changed", vm.Status.Text, StringComparison.Ordinal);
    }

    private static async Task WaitIdle(SectionBoxViewModel vm)
    {
        for (var i = 0; i < 100 && vm.IsBusy; i++)
        {
            await Task.Delay(10);
        }
    }
}
