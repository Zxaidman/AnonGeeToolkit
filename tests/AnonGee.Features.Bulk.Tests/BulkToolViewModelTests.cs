using AnonGee.Core.Bulk;
using AnonGee.Core.Bulk.Duplicate;
using AnonGee.Core.Bulk.Filters;
using AnonGee.Core.Bulk.Numbering;
using AnonGee.Core.Bulk.Parameters;
using AnonGee.Core.Bulk.Purge;
using AnonGee.Core.Filters.Parameters;
using AnonGee.Core.Settings;
using AnonGee.Core.Text;
using AnonGee.Features.Bulk.Duplicate;
using AnonGee.Features.Bulk.ParameterEdit;
using AnonGee.Features.Bulk.Purge;
using AnonGee.Features.Bulk.Renumber;
using AnonGee.Features.Bulk.Shared;
using AnonGee.Features.Bulk.ViewFilters;
using AnonGee.Features.Bulk.ViewTemplateApply;
using AnonGee.Features.Bulk.WorksetAssign;
using AnonGee.Revit.Views;
using AnonGee.UI.Bulk;
using AnonGee.UI.Lists;
using AnonGee.UI.Status;

namespace AnonGee.Features.Bulk.Tests;

public class ParameterEditViewModelTests
{
    [Fact]
    public async Task Sets_a_value_on_the_ticked_elements_and_skips_read_only_ones()
    {
        var repo = new FakeParameterEdit();
        repo.Items.AddRange([new NamedItem(1, "Door A"), new NamedItem(2, "Door B")]);
        repo.Targets.AddRange([
            new ParameterTarget(1, "Door A", ParameterStorage.Text, "D1", "D1", false),
            new ParameterTarget(2, "Door B", ParameterStorage.Text, "D2", "D2", true),
        ]);
        var vm = new ParameterEditViewModel(repo, Fake.Picker(BulkCapabilities.EditParameters, BulkKinds.Doors));
        await vm.LoadCommand.ExecuteAsync(null);

        vm.Parameter = "Mark";
        vm.Value = "X";

        Assert.Equal(["Comments", "Mark"], vm.Parameters);
        Assert.Equal(ChangeState.Change, vm.Preview.Single(r => r.Id == 1).State);
        Assert.NotEqual(ChangeState.Change, vm.Preview.Single(r => r.Id == 2).State);

        await vm.ApplyCommand.ExecuteAsync(null);

        Assert.Equal([1L], repo.Applied.Select(s => s.Id));
    }

    [Fact]
    public async Task Asks_for_a_parameter_before_previewing()
    {
        var repo = new FakeParameterEdit();
        repo.Items.Add(new NamedItem(1, "Door A"));
        var vm = new ParameterEditViewModel(repo, Fake.Picker(BulkCapabilities.EditParameters, BulkKinds.Doors));
        await vm.LoadCommand.ExecuteAsync(null);

        Assert.Equal("Pick the parameter to edit.", vm.PreviewText);
        Assert.False(vm.ApplyCommand.CanExecute(null));
    }

    private static ElementFacts Facts(long id, string level, string comments) =>
        new(id, "Door", "Doors", level, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Comments"] = comments });

    private static async Task<(FakeParameterEdit Repo, ParameterEditViewModel Vm)> TwoDoorsAsync(ISettingsStore? settings = null)
    {
        var repo = new FakeParameterEdit();
        repo.Items.AddRange([new NamedItem(1, "Door A"), new NamedItem(2, "Door B")]);
        repo.Targets.AddRange([
            new ParameterTarget(1, "Door A", ParameterStorage.Text, "", "", false, Facts(1, "L1", "fire")),
            new ParameterTarget(2, "Door B", ParameterStorage.Text, "", "", false, Facts(2, "L2", "plain")),
        ]);
        var vm = new ParameterEditViewModel(repo, Fake.Picker(BulkCapabilities.EditParameters, BulkKinds.Doors, settings));
        await vm.LoadCommand.ExecuteAsync(null);
        if (vm.Parameter.Length == 0)
        {
            vm.Parameter = "Mark";
        }

        return (repo, vm);
    }

    [Fact]
    public async Task A_formula_token_reads_its_parameter_and_fills_the_preview()
    {
        var (repo, vm) = await TwoDoorsAsync();

        vm.Operation = ParameterOperation.Formula;
        vm.Value = "{Comments}-{Level}";

        Assert.Contains(repo.Reads, fields => fields.Contains("Comments"));
        Assert.DoesNotContain(repo.Reads, fields => fields.Contains("Level")); // built in, read with every element
        Assert.Equal(["fire-L1", "plain-L2"], vm.Preview.Select(r => r.After));
    }

    [Fact]
    public async Task Where_conditions_narrow_the_preview_apply_and_select()
    {
        var (repo, vm) = await TwoDoorsAsync();
        vm.Value = "X";

        var row = vm.Where.Rows.Single();
        row.Field = "Comments";
        row.Value = "fire";

        Assert.Equal([1L], vm.Preview.Select(r => r.Id));
        Assert.Equal([1L], vm.List.View.Cast<SelectableItem<long>>().Select(i => i.Value)); // The list shows only what passes.

        await vm.SelectCommand.ExecuteAsync(null);
        await vm.ApplyCommand.ExecuteAsync(null);

        Assert.Equal([1L], repo.Selected);
        Assert.Equal([1L], repo.Applied.Select(s => s.Id));
    }

    [Fact]
    public async Task No_element_passing_the_conditions_is_said_plainly()
    {
        var (_, vm) = await TwoDoorsAsync();
        vm.Value = "X";

        var row = vm.Where.Rows.Single();
        row.Field = "Level";
        row.Value = "L9";

        Assert.Empty(vm.Preview);
        Assert.Equal("No ticked door passes the conditions.", vm.PreviewText);
    }

    [Fact]
    public async Task The_filter_works_before_a_parameter_is_picked()
    {
        var repo = new FakeParameterEdit();
        repo.Items.AddRange([new NamedItem(1, "Door A"), new NamedItem(2, "Door B")]);
        repo.Targets.AddRange([
            new ParameterTarget(1, "Door A", ParameterStorage.Text, "", "", false, Facts(1, "L1", "fire")),
            new ParameterTarget(2, "Door B", ParameterStorage.Text, "", "", false, Facts(2, "L2", "plain")),
        ]);
        var vm = new ParameterEditViewModel(repo, Fake.Picker(BulkCapabilities.EditParameters, BulkKinds.Doors));
        await vm.LoadCommand.ExecuteAsync(null);

        var row = vm.Where.Rows.Single();
        Assert.Equal(string.Empty, row.Field); // No Category repeated from the element type.
        row.Field = "Level";
        row.Value = "L2";

        Assert.Equal([2L], vm.List.View.Cast<SelectableItem<long>>().Select(i => i.Value));
    }

    [Fact]
    public async Task Add_text_is_one_choice_for_before_and_after()
    {
        var (_, vm) = await TwoDoorsAsync();

        vm.IsAddText = true;
        Assert.Equal(ParameterOperation.Prefix, vm.Operation);
        vm.AddAtEnd = true;
        Assert.Equal(ParameterOperation.Suffix, vm.Operation);
        vm.IsAddText = false; // Another How unticks it; that How sets the operation.
        Assert.Equal(ParameterOperation.Suffix, vm.Operation);
        Assert.Equal("Text to add", vm.ValueLabel);
    }

    [Fact]
    public async Task Choices_come_back_next_time_and_Reset_clears_them()
    {
        var settings = new MemorySettings();
        var (_, first) = await TwoDoorsAsync(settings);
        first.Operation = ParameterOperation.Calculate;
        first.Factor = 1.1;
        first.Where.Rows.Single().Field = "Comments";
        first.Where.Rows.Single().Value = "fire";
        first.SaveChoices();

        var (_, second) = await TwoDoorsAsync(settings);
        Assert.Equal("Mark", second.Parameter);
        Assert.Equal(ParameterOperation.Calculate, second.Operation);
        Assert.Equal(1.1, second.Factor);
        Assert.Equal(new ElementCondition("Comments", ConditionOperator.Equals, "fire"), second.Where.Conditions.Single());

        second.ResetCommand.Execute(null);
        Assert.Equal(string.Empty, second.Parameter);
        Assert.Equal(ParameterOperation.Set, second.Operation);
        Assert.Empty(second.Where.Conditions);
        Assert.Equal(2, second.List.View.Cast<object>().Count());
    }

    [Fact]
    public async Task A_sequence_numbers_the_ticked_elements_in_list_order()
    {
        var (_, vm) = await TwoDoorsAsync();

        vm.Operation = ParameterOperation.Sequence;
        vm.Value = "D-01";

        Assert.Equal(["D-01", "D-02"], vm.Preview.Select(r => r.After));
    }
}

public class RenumberViewModelTests
{
    [Fact]
    public async Task Swapping_two_sheet_numbers_runs_in_two_phases()
    {
        var repo = new FakeRenumber();
        repo.Items.AddRange([new NumberedItem(1, "Plan", "A102"), new NumberedItem(2, "Section", "A101")]);
        var vm = new RenumberViewModel(repo, Fake.Picker(BulkCapabilities.Renumber, BulkKinds.Sheets));
        await vm.LoadCommand.ExecuteAsync(null);

        vm.Order = NumberingOrder.ByName;
        vm.Prefix = "A1";
        vm.Digits = 2;

        Assert.Equal(["A101", "A102"], vm.Preview.Select(r => r.After));
        await vm.ApplyCommand.ExecuteAsync(null);

        Assert.True(repo.TwoPhase);
        Assert.Equal(2, repo.Applied.Count);
    }

    [Fact]
    public async Task A_number_held_by_an_unticked_sheet_is_a_conflict()
    {
        var repo = new FakeRenumber();
        repo.Items.AddRange([new NumberedItem(1, "Plan", "A100"), new NumberedItem(2, "Section", "A101")]);
        var vm = new RenumberViewModel(repo, Fake.Picker(BulkCapabilities.Renumber, BulkKinds.Sheets));
        await vm.LoadCommand.ExecuteAsync(null);
        vm.List.Items.Single(i => i.Label == "Section").IsChecked = false;

        vm.Prefix = "A";
        vm.Start = 101;
        vm.Digits = 3;

        Assert.Equal(ChangeState.Conflict, vm.Preview.Single().State);
        Assert.False(vm.ApplyCommand.CanExecute(null));
    }
}

public class DuplicateViewModelTests
{
    [Fact]
    public async Task Names_copies_uniquely_and_lists_refused_views_as_skipped()
    {
        var repo = new FakeDuplicate();
        repo.Items.AddRange([new NamedItem(1, "Level 1"), new NamedItem(2, "Legend"), new NamedItem(3, "Level 1 Copy 1")]);
        repo.Refusals[(2, DuplicateMode.AsDependent)] = "This view type cannot have dependent views";
        var vm = new DuplicateViewModel(repo, Fake.Picker(BulkCapabilities.Duplicate, BulkKinds.Views));
        await vm.LoadCommand.ExecuteAsync(null);
        foreach (var item in vm.List.Items.Where(i => i.Label is "Level 1" or "Legend"))
        {
            item.IsChecked = true;
        }

        vm.Mode = DuplicateMode.AsDependent;

        Assert.Equal("Level 1 Copy 2", vm.Preview.Single(r => r.State == ChangeState.Change).After);
        Assert.Equal(ChangeState.Skip, vm.Preview.Single(r => r.Id == 2).State);
        await vm.ApplyCommand.ExecuteAsync(null);
        Assert.Equal(StatusMessage.Success("Created 1 copy"), vm.Status);
    }

    [Fact]
    public async Task A_pattern_without_tokens_is_refused()
    {
        var repo = new FakeDuplicate();
        repo.Items.Add(new NamedItem(1, "Level 1"));
        var vm = new DuplicateViewModel(repo, Fake.Picker(BulkCapabilities.Duplicate, BulkKinds.Views));
        await vm.LoadCommand.ExecuteAsync(null);
        vm.List.Items.Single().IsChecked = true;

        vm.Pattern = "Copy";

        Assert.Empty(vm.Preview);
        Assert.Contains("{name}", vm.PreviewText, StringComparison.Ordinal);
    }
}

public class PurgeViewModelTests
{
    [Fact]
    public async Task Starts_with_nothing_ticked_and_purges_only_what_is_ticked()
    {
        var repo = new FakePurge();
        repo.Candidates.AddRange([
            new PurgeCandidate(1, "Brick", BulkKinds.Materials, "Masonry"),
            new PurgeCandidate(2, "Glass", BulkKinds.Materials, "Glass"),
        ]);
        var vm = new PurgeViewModel(repo, Fake.Picker(BulkCapabilities.Purge, BulkKinds.Materials));
        await vm.LoadCommand.ExecuteAsync(null);
        Assert.Empty(vm.Preview);

        vm.List.Items.Single(i => i.Label == "Glass").IsChecked = true;
        await vm.ApplyCommand.ExecuteAsync(null);

        Assert.Equal([2L], repo.Purged.Select(c => c.Id));
    }

    [Fact]
    public async Task Deep_scan_reloads_with_nested_items()
    {
        var repo = new FakePurge();
        repo.Candidates.AddRange([
            new PurgeCandidate(1, "Brick", BulkKinds.Materials, "Masonry"),
            new PurgeCandidate(2, "Brick backing", BulkKinds.Materials, "Masonry", Pass: 2),
        ]);
        var vm = new PurgeViewModel(repo, Fake.Picker(BulkCapabilities.Purge, BulkKinds.Materials));
        await vm.LoadCommand.ExecuteAsync(null);
        Assert.Single(vm.List.Items);

        vm.DeepScan = true;
        await Task.Yield();

        Assert.True(repo.LastDeep);
        Assert.Equal(2, vm.List.Items.Count);
    }
}

public class RuleAssignViewModelTests
{
    private static readonly Dictionary<string, string> NoParameters = [];

    [Fact]
    public async Task First_matching_rule_sets_the_workset_and_unmatched_elements_are_listed_as_skipped()
    {
        var repo = new FakeWorksets();
        repo.Facts.AddRange([
            new ElementFacts(1, "Wall A", "Walls", "Level 1", NoParameters),
            new ElementFacts(2, "Wall B", "Walls", "Level 2", NoParameters),
            new ElementFacts(3, "Wall C", "Walls", "Level 1", NoParameters),
        ]);
        repo.Targets.AddRange([new NamedItem(10, "Shell"), new NamedItem(11, "Interior")]);
        repo.Current[3] = new AssignCurrent("Shell", new HashSet<long> { 10 });
        var vm = new WorksetAssignViewModel(repo, Fake.Picker(BulkCapabilities.AssignWorkset, BulkKinds.Walls));
        await vm.LoadCommand.ExecuteAsync(null);

        var rule = vm.Rules.Rows.Single();
        rule.Field = ElementFacts.LevelField;
        rule.Value = "Level 1";
        rule.Target = "Shell";

        Assert.Equal(ChangeState.Change, vm.Preview.Single(r => r.Id == 1).State);
        Assert.Equal(ChangeState.Skip, vm.Preview.Single(r => r.Id == 2).State);
        Assert.Equal(ChangeState.Unchanged, vm.Preview.Single(r => r.Id == 3).State);

        await vm.ApplyCommand.ExecuteAsync(null);
        Assert.Equal([new AssignStep(1, 10, "Shell")], repo.Applied);
    }

    [Fact]
    public async Task An_unknown_target_is_named_instead_of_previewed()
    {
        var repo = new FakeWorksets();
        repo.Facts.Add(new ElementFacts(1, "Wall A", "Walls", "Level 1", NoParameters));
        var vm = new WorksetAssignViewModel(repo, Fake.Picker(BulkCapabilities.AssignWorkset, BulkKinds.Walls));
        await vm.LoadCommand.ExecuteAsync(null);

        vm.Rules.Rows.Single().Target = "Missing";

        Assert.Equal("Not in this model: Missing.", vm.PreviewText);
    }
}

public class ViewFiltersViewModelTests
{
    private static BulkKindPicker Picker() =>
        new(new MemorySettings(), "Bulk.ViewFilters", [BulkKinds.Get(BulkKinds.Views), BulkKinds.Get(BulkKinds.ViewTemplates)], [BulkKinds.Views]);

    private static FakeViewFilters ThreeViews()
    {
        var repo = new FakeViewFilters();
        repo.Items.AddRange([new NamedItem(1, "L1 Plan", "Floor Plan"), new NamedItem(2, "L2 Plan", "Floor Plan"), new NamedItem(3, "L3 Plan", "Floor Plan")]);
        repo.Filters.AddRange([new NamedItem(20, "Fire rated"), new NamedItem(21, "Structural")]);
        repo.Holders[1] = new FilterHolder(1, [20]);
        repo.Holders[2] = new FilterHolder(2, []);
        repo.Holders[3] = new FilterHolder(3, [], "A-Plan");
        return repo;
    }

    [Fact]
    public async Task Adds_a_set_of_filters_and_skips_template_controlled_views()
    {
        var repo = ThreeViews();
        var vm = new ViewFiltersViewModel(repo, Picker());
        await vm.LoadCommand.ExecuteAsync(null);
        vm.List.SelectAllCommand.Execute(null);

        Assert.Equal("Tick the filters to add.", vm.PreviewText);

        vm.Filters.SelectAllCommand.Execute(null);

        var first = vm.Preview.Single(r => r.Id == 1);
        Assert.Equal(("Fire rated", "Fire rated, Structural"), (first.Before, first.After));
        Assert.Equal(ChangeState.Skip, vm.Preview.Single(r => r.Id == 3).State);
        Assert.True(vm.HasControlledViews);

        await vm.ApplyCommand.ExecuteAsync(null);

        Assert.Equal([1L, 2L], repo.Applied.Select(s => s.Id));
        Assert.Equal(ViewTemplateFix.None, repo.Fix);
    }

    [Fact]
    public async Task Removes_filters_and_passes_the_template_choice_on()
    {
        var repo = ThreeViews();
        repo.Holders[3] = new FilterHolder(3, [20], "A-Plan");
        var vm = new ViewFiltersViewModel(repo, Picker());
        await vm.LoadCommand.ExecuteAsync(null);
        vm.List.SelectAllCommand.Execute(null);
        vm.Filters.Items.Single(f => f.Value == 20).IsChecked = true;

        vm.Action = FilterSetAction.Remove;
        vm.TemplateFix = ViewTemplateFix.ReleaseSetting;

        Assert.Equal(ChangeState.Unchanged, vm.Preview.Single(r => r.Id == 2).State);
        await vm.ApplyCommand.ExecuteAsync(null);

        Assert.Equal([1L, 3L], repo.Applied.Select(s => s.Id));
        Assert.All(repo.Applied, s => Assert.Equal([20L], s.Remove));
        Assert.Equal(ViewTemplateFix.ReleaseSetting, repo.Fix);
    }
}
