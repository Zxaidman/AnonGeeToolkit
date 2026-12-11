using AnonGee.Core.Annotation;
using AnonGee.Features.Annotation.TagAnnotate;
using AnonGee.Revit.Documents;
using AnonGee.UI.Status;

namespace AnonGee.Features.Annotation.Tests;

public class TagAnnotateViewModelTests
{
    private static async Task<(TagAnnotateViewModel Vm, FakeRepository Repo, MemorySettings Settings)> LoadedAsync()
    {
        var repo = new FakeRepository();
        var settings = new MemorySettings();
        var vm = new TagAnnotateViewModel(repo, settings);
        await vm.LoadCommand.ExecuteAsync(null);
        return (vm, repo, settings);
    }

    [Fact]
    public async Task Ticks_only_categories_that_have_untagged_elements_and_a_tag()
    {
        var (vm, _, _) = await LoadedAsync();

        Assert.Equal(["Doors", "Walls", "Furniture"], vm.Categories.Select(c => c.Name));
        Assert.True(vm.Categories[0].IsChecked);
        Assert.False(vm.Categories[1].IsChecked);           // All tagged.
        Assert.Equal("All tagged", vm.Categories[1].State);
        Assert.False(vm.Categories[2].IsChecked);           // No tag family loaded.
        Assert.True(vm.Categories[2].IsWarning);
        Assert.Equal("No tag loaded", vm.Categories[2].State);
        Assert.Equal("Level 1 · 1:100", vm.ViewLabel);
        Assert.Contains("5 elements to tag in 1 category", vm.Summary, StringComparison.Ordinal);
        Assert.EndsWith("No tag family loaded for Furniture.", vm.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_category_that_cannot_be_tagged_cannot_be_ticked()
    {
        var (vm, _, _) = await LoadedAsync();

        vm.Categories[2].IsChecked = true;

        Assert.False(vm.Categories[2].IsChecked);
    }

    [Fact]
    public async Task Tag_sends_the_ticked_categories_with_the_chosen_type_and_options()
    {
        var (vm, repo, _) = await LoadedAsync();
        vm.Categories[0].SelectedTagType = FakeRepository.DoorTagLarge;
        vm.Position = TagPosition.Right;
        vm.OffsetPaperMm = 3;
        vm.Leader = true;

        await vm.RunCommand.ExecuteAsync(null);

        var (requests, options) = Assert.Single(repo.Tagged);
        var request = Assert.Single(requests);
        Assert.Equal(new TagRequest(-2000023, 901), request);
        Assert.Equal(new TagOptions(TagPosition.Right, 3, true, TagOrientationChoice.Horizontal), options);
        Assert.Equal(StatusKind.Success, vm.Status.Kind);
        Assert.Equal("Placed 5 tags", vm.Status.Text);
        Assert.Equal(2, repo.Loads); // Read again after the run.
    }

    [Fact]
    public async Task Tag_cannot_run_with_nothing_ticked()
    {
        var (vm, _, _) = await LoadedAsync();

        vm.Categories[0].IsChecked = false;

        Assert.False(vm.RunCommand.CanExecute(null));
        Assert.Equal("Tick a category with untagged elements. No tag family loaded for Furniture.", vm.Summary);
    }

    [Fact]
    public async Task Refresh_keeps_ticks_and_tag_type_picks()
    {
        var (vm, _, _) = await LoadedAsync();
        vm.Categories[0].SelectedTagType = FakeRepository.DoorTagLarge;

        await vm.LoadCommand.ExecuteAsync(null);

        Assert.Equal(901, vm.Categories[0].SelectedTagType?.Id);
        Assert.True(vm.Categories[0].IsChecked);
    }

    [Fact]
    public async Task Arrange_sends_mode_scope_and_gap()
    {
        var (vm, repo, _) = await LoadedAsync();
        vm.Mode = AnnotateMode.Arrange;
        vm.ArrangeMode = ArrangeMode.StackColumn;
        vm.ArrangeScope = ArrangeScope.AllInView;
        vm.GapPaperMm = 1.5;

        Assert.True(vm.UsesGap);
        Assert.Equal("Arrange Tags", vm.RunText);
        Assert.Equal("All 20 tags in this view will move.", vm.Summary);
        await vm.RunCommand.ExecuteAsync(null);

        Assert.Equal(new ArrangeOptions(ArrangeMode.StackColumn, ArrangeScope.AllInView, 1.5), Assert.Single(repo.Arranged));
    }

    [Fact]
    public async Task Dimension_needs_something_ticked_and_sends_the_options()
    {
        var (vm, repo, _) = await LoadedAsync();
        vm.ModeIndex = 2;
        vm.Grids = false;
        vm.Levels = false;
        vm.WallThickness = false;
        vm.SelectedElements = false;
        Assert.False(vm.RunCommand.CanExecute(null));
        Assert.Equal("Tick grids, levels, walls or selected elements.", vm.Summary);

        vm.Grids = true;
        vm.SelectedElements = true;
        Assert.Equal("Dimension grids, 2 selected elements in 1 view.", vm.Summary);
        await vm.RunCommand.ExecuteAsync(null);

        var (views, options) = Assert.Single(repo.Dimensioned);
        Assert.Equal([42L], views); // The active view starts ticked.
        Assert.True(options.Grids);
        Assert.True(options.SelectedElements);
        Assert.False(options.WallThickness);
    }

    [Fact]
    public async Task Dimension_runs_in_every_ticked_view_and_keeps_the_ticks_after_a_refresh()
    {
        var (vm, repo, _) = await LoadedAsync();
        vm.Mode = AnnotateMode.Dimension;
        vm.Grids = true;
        vm.Views.Items.Single(v => v.Value == 50).IsChecked = true;

        await vm.RunCommand.ExecuteAsync(null); // Reads the model again afterwards.

        Assert.Equal([42L, 50L], repo.Dimensioned.Single().Views);
        Assert.Equal([42L, 50L], vm.Views.CheckedValues);
    }

    [Fact]
    public async Task Dimension_works_on_other_views_when_the_active_one_cannot_be_annotated()
    {
        var repo = new FakeRepository();
        repo.Snapshot = ViewSnapshot.NotAnnotatable(FakeRepository.Model, 7, "Sheet A101", repo.Snapshot.Views);
        var vm = new TagAnnotateViewModel(repo, new MemorySettings()) { Mode = AnnotateMode.Dimension, Grids = true };
        await vm.LoadCommand.ExecuteAsync(null);

        Assert.Empty(vm.Views.CheckedValues);
        Assert.False(vm.RunCommand.CanExecute(null));

        vm.Views.Items[1].IsChecked = true;

        Assert.True(vm.RunCommand.CanExecute(null));
    }

    [Fact]
    public async Task Paper_distances_are_clamped_to_a_sane_range()
    {
        var (vm, _, _) = await LoadedAsync();

        vm.OffsetPaperMm = -4;
        vm.InsetPaperMm = 1e6;
        vm.GapPaperMm = double.NaN;

        Assert.Equal(0, vm.OffsetPaperMm);
        Assert.Equal(100, vm.InsetPaperMm);
        Assert.Equal(0, vm.GapPaperMm);
    }

    [Fact]
    public async Task A_view_that_cannot_be_annotated_disables_the_run()
    {
        var repo = new FakeRepository { Snapshot = ViewSnapshot.NotAnnotatable(FakeRepository.Model, 7, "3D View 1", []) };
        var vm = new TagAnnotateViewModel(repo, new MemorySettings());

        await vm.LoadCommand.ExecuteAsync(null);

        Assert.False(vm.RunCommand.CanExecute(null));
        Assert.Equal(StatusKind.Error, vm.Status.Kind);
        Assert.Equal("3D View 1 · can't annotate", vm.ViewLabel);
    }

    [Fact]
    public async Task A_changed_view_is_reported_and_read_again()
    {
        var (vm, repo, _) = await LoadedAsync();
        repo.FailNext = new ModelChangedException("The active view changed.");

        await vm.RunCommand.ExecuteAsync(null);

        Assert.Equal(StatusMessage.Error("The active view changed."), vm.Status);
        Assert.Equal(2, repo.Loads);
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task Options_are_remembered_for_next_time()
    {
        var (vm, _, settings) = await LoadedAsync();
        vm.Mode = AnnotateMode.Dimension;
        vm.BothEnds = true;
        vm.StringGapPaperMm = 9;
        await vm.RunCommand.ExecuteAsync(null);

        var next = new TagAnnotateViewModel(new FakeRepository(), settings);

        Assert.Equal(AnnotateMode.Dimension, next.Mode);
        Assert.True(next.BothEnds);
        Assert.Equal(9, next.StringGapPaperMm);
    }
}
