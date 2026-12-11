using AnonGee.Core.Bulk;
using AnonGee.Core.Bulk.Duplicate;
using AnonGee.Core.Bulk.Numbering;
using AnonGee.Core.Bulk.Parameters;
using AnonGee.Core.Bulk.Purge;
using AnonGee.Core.Filters.Parameters;
using AnonGee.Core.Text;
using AnonGee.Features.Bulk.Duplicate;
using AnonGee.Features.Bulk.ParameterEdit;
using AnonGee.Features.Bulk.Purge;
using AnonGee.Features.Bulk.Renumber;
using AnonGee.Features.Bulk.Shared;
using AnonGee.Features.Bulk.ViewTemplateApply;
using AnonGee.Features.Bulk.WorksetAssign;
using AnonGee.Revit.Views;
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

    private static async Task<(FakeParameterEdit Repo, ParameterEditViewModel Vm)> TwoDoorsAsync()
    {
        var repo = new FakeParameterEdit();
        repo.Items.AddRange([new NamedItem(1, "Door A"), new NamedItem(2, "Door B")]);
        repo.Targets.AddRange([
            new ParameterTarget(1, "Door A", ParameterStorage.Text, "", "", false, Facts(1, "L1", "fire")),
            new ParameterTarget(2, "Door B", ParameterStorage.Text, "", "", false, Facts(2, "L2", "plain")),
        ]);
        var vm = new ParameterEditViewModel(repo, Fake.Picker(BulkCapabilities.EditParameters, BulkKinds.Doors));
        await vm.LoadCommand.ExecuteAsync(null);
        vm.Parameter = "Mark";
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
        Assert.Equal("1 condition", vm.WhereSummary);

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
    public async Task A_filter_already_on_the_view_changes_nothing_and_the_template_choice_is_passed_on()
    {
        var repo = new FakeTemplates();
        repo.Facts.AddRange([
            new ElementFacts(1, "L1 Plan", "Floor Plan", "Level 1", NoParameters),
            new ElementFacts(2, "L2 Plan", "Floor Plan", "Level 2", NoParameters),
        ]);
        repo.Targets.Add(new NamedItem(20, "Fire rated"));
        repo.Current[1] = new AssignCurrent("Fire rated", new HashSet<long> { 20 });
        repo.Current[2] = new AssignCurrent(string.Empty, new HashSet<long>());
        var vm = new ViewTemplateApplyViewModel(repo, Fake.Picker(BulkCapabilities.ApplyToViews, BulkKinds.Filters));
        await vm.LoadCommand.ExecuteAsync(null);

        vm.Rules.Rows.Single().Field = ElementFacts.CategoryField;
        vm.Rules.Rows.Single().Value = "Floor Plan";
        vm.Rules.Rows.Single().Target = "Fire rated";
        vm.TemplateFix = ViewTemplateFix.RemoveTemplate;

        Assert.True(vm.IsFilters);
        Assert.Equal(ChangeState.Unchanged, vm.Preview.Single(r => r.Id == 1).State);
        await vm.ApplyCommand.ExecuteAsync(null);
        Assert.Equal([2L], repo.Applied.Select(s => s.Id));
        Assert.Equal(ViewTemplateFix.RemoveTemplate, repo.Fix);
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
