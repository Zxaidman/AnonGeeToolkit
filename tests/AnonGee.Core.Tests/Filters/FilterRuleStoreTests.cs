using AnonGee.Core.Filters;

namespace AnonGee.Core.Tests.Filters;

// Ported from tests/test_filterrules.py (StorePathTests, StoreRoundTripTests, StoreToleranceTests,
// DestinationTests, PartitionTests, SaveAllTests, SharedStoreTests, ImportExportTests).
// The Python tests point ANONGEE_PREFS_DIR at a temp folder; here the folder is passed in.
public sealed class FilterRuleStoreTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("anongee-filters-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private FilterRuleStore Store() => new(Path.Combine(_root, "machine"), "test");

    private string At(params string[] parts) => Path.Combine([_root, .. parts]);

    [Fact]
    public void The_project_store_sits_beside_the_model_in_an_anongee_folder()
    {
        Assert.Equal(@"C:\Jobs\Tower\AnonGee\filter_view_rules.json", FilterRuleStore.ProjectPath(@"C:\Jobs\Tower\Tower.rvt"));
        Assert.Equal("/jobs/tower/AnonGee/filter_view_rules.json", FilterRuleStore.ProjectPath("/jobs/tower/Tower.rvt"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Tower.rvt")]
    public void An_unsaved_model_has_no_project_store(string? path) => Assert.Null(FilterRuleStore.ProjectPath(path));

    [Fact]
    public void A_missing_file_loads_as_an_empty_set() => Assert.Empty(FilterRuleStore.Load(At("nope.json")));

    [Fact]
    public void A_saved_set_loads_back_the_same()
    {
        var store = Store();
        var set = new FilterRuleSet([Make.Rule("A"), Make.Rule("B")]);
        Assert.Null(store.Save(set, store.MachinePath));
        var back = FilterRuleStore.Load(store.MachinePath, RuleSource.Machine);
        Assert.Equal(set.Select(Make.Json), back.Select(Make.Json));
        Assert.All(back, r => Assert.Equal(RuleSource.Machine, r.Source));
    }

    [Fact]
    public void The_file_carries_a_schema_and_version_and_no_source()
    {
        var store = Store();
        store.Save([Make.Rule(source: RuleSource.Project)], store.MachinePath);
        var text = File.ReadAllText(store.MachinePath);
        var data = FilterRuleJson.ParseObject(text)!;
        Assert.Equal(1, (int)data["schema"]!);
        Assert.Equal("test", (string)data["version"]!);
        Assert.DoesNotContain("\"source\"", text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_save_creates_the_folder_and_leaves_no_temp_file()
    {
        var store = Store();
        var path = At("deep", "er", "rules.json");
        Assert.Null(store.Save([Make.Rule()], path));
        Assert.Equal(["rules.json"], Directory.GetFiles(At("deep", "er")).Select(Path.GetFileName));
    }

    [Theory]
    [InlineData("this is not json {")]
    [InlineData("[1, 2, 3]")]
    [InlineData("{\"rules\": \"no\"}")]
    [InlineData("")]
    public void A_damaged_file_loads_as_empty_rather_than_throwing(string text)
    {
        var path = At("bad.json");
        File.WriteAllText(path, text);
        Assert.Empty(FilterRuleStore.Load(path));
    }

    [Fact]
    public void One_bad_rule_does_not_cost_the_rest()
    {
        var path = At("mixed.json");
        File.WriteAllText(path, """{"rules": [{"name": "good", "categories": ["Walls"]}, 7, {"name": "also good"}]}""");
        Assert.Equal(["good", "also good"], FilterRuleStore.Load(path).Select(r => r.Name));
    }

    [Theory]
    [InlineData(RuleSource.Project, true, false, RuleSource.Project)]
    [InlineData(RuleSource.Project, false, false, RuleSource.Machine)]
    [InlineData(RuleSource.Shared, false, true, RuleSource.Shared)]
    [InlineData(RuleSource.Shared, true, false, RuleSource.Machine)]
    [InlineData(RuleSource.Machine, true, true, RuleSource.Machine)]
    [InlineData("", true, true, RuleSource.Machine)]
    [InlineData(null, true, true, RuleSource.Machine)]
    public void A_rule_goes_where_it_asked_unless_that_store_does_not_exist(string? wanted, bool project, bool shared, string expected) =>
        Assert.Equal(expected, FilterRuleStore.Destination(wanted, project, shared));

    [Fact]
    public void Partition_splits_by_store_in_set_order_and_downgrades_missing_stores()
    {
        var rules = new[] { Make.Rule("M", source: RuleSource.Machine), Make.Rule("P", source: RuleSource.Project), Make.Rule("S", source: RuleSource.Shared), Make.Rule("P2", source: RuleSource.Project) };
        var split = FilterRuleStore.Partition(rules);
        Assert.Equal(["P", "P2"], split[RuleSource.Project].Select(r => r.Name));
        Assert.Equal(["S"], split[RuleSource.Shared].Select(r => r.Name));
        var noProject = FilterRuleStore.Partition(rules, projectAvailable: false, sharedAvailable: false);
        Assert.Equal(["M", "P", "S", "P2"], noProject[RuleSource.Machine].Select(r => r.Name));
        Assert.Empty(noProject[RuleSource.Project]);
    }

    [Fact]
    public void Save_all_writes_each_store_and_load_all_reads_them_back_marked()
    {
        var store = Store();
        var project = At("model", "AnonGee", FilterRuleStore.FileName);
        var shared = At("share", "team.json");
        var rules = new[] { Make.Rule("M", source: RuleSource.Machine), Make.Rule("P", source: RuleSource.Project), Make.Rule("S", source: RuleSource.Shared) };
        Assert.True(store.SaveAll(rules, project, shared).Ok);
        var back = store.LoadAll(project, shared);
        Assert.Equal(["M", "P", "S"], back.Select(r => r.Name));
        Assert.Equal([RuleSource.Machine, RuleSource.Project, RuleSource.Shared], back.Select(r => r.Source));
    }

    [Fact]
    public void An_unused_project_store_is_not_created_but_an_emptied_one_is_emptied()
    {
        var store = Store();
        var project = At("model", "AnonGee", FilterRuleStore.FileName);
        Assert.True(store.SaveAll([Make.Rule("M", source: RuleSource.Machine)], project).Ok);
        Assert.False(File.Exists(project));

        store.SaveAll([Make.Rule("P", source: RuleSource.Project)], project);
        Assert.Single(FilterRuleStore.Load(project));
        store.SaveAll([], project);
        Assert.True(File.Exists(project));
        Assert.Empty(FilterRuleStore.Load(project));
    }

    [Fact]
    public void Moving_a_rule_between_stores_writes_both()
    {
        var store = Store();
        var project = At("model", "AnonGee", FilterRuleStore.FileName);
        var rule = Make.Rule("Moving", source: RuleSource.Project);
        store.SaveAll([rule], project);
        rule.Source = RuleSource.Machine;
        store.SaveAll([rule], project);
        Assert.Empty(FilterRuleStore.Load(project));
        Assert.Single(FilterRuleStore.Load(store.MachinePath));
    }

    [Fact]
    public void A_store_that_will_not_write_is_named_and_the_others_still_save()
    {
        var store = Store();
        var blocker = At("blocker");
        File.WriteAllText(blocker, "a file where a folder should be");
        var project = Path.Combine(blocker, "AnonGee", FilterRuleStore.FileName);
        var result = store.SaveAll([Make.Rule("M", source: RuleSource.Machine), Make.Rule("P", source: RuleSource.Project)], project);
        Assert.False(result.Ok);
        Assert.Single(result.Problems);
        Assert.StartsWith("the project store would not write", result.Problems[0], StringComparison.Ordinal);
        Assert.Single(FilterRuleStore.Load(store.MachinePath));
    }

    [Fact]
    public void The_shared_path_and_filter_prefix_are_remembered_per_workstation()
    {
        var store = Store();
        Assert.Null(store.SharedPath());
        Assert.Null(store.FilterPrefix());
        Assert.Null(store.SetSharedPath(@"\\server\bim\rules.json"));
        Assert.Null(store.SetFilterPrefix("XX - "));
        var again = Store();
        Assert.Equal(@"\\server\bim\rules.json", again.SharedPath());
        Assert.Equal("XX - ", again.FilterPrefix());
        again.SetSharedPath(null);
        Assert.Null(Store().SharedPath());
        Assert.Equal("XX - ", Store().FilterPrefix());
    }

    [Fact]
    public void An_export_imports_back_and_carries_no_source()
    {
        var store = Store();
        var path = At("out", "export.json");
        Assert.Null(store.Export([Make.Rule("A", source: RuleSource.Shared), Make.Rule("B")], path));
        var (rules, problem) = FilterRuleStore.Import(path);
        Assert.Equal(string.Empty, problem);
        Assert.Equal(["A", "B"], rules!.Select(r => r.Name));
        Assert.All(rules!, r => Assert.Equal(string.Empty, r.Source));
    }

    [Fact]
    public void Import_says_why_a_file_cannot_be_used()
    {
        var missing = FilterRuleStore.Import(At("missing.json"));
        Assert.Null(missing.Rules);
        Assert.Contains("could not be read", missing.Problem, StringComparison.Ordinal);

        File.WriteAllText(At("norules.json"), """{"something": 1}""");
        Assert.Contains("has no rules in it", FilterRuleStore.Import(At("norules.json")).Problem, StringComparison.Ordinal);

        File.WriteAllText(At("empty.json"), """{"rules": []}""");
        Assert.Contains("holds no rules", FilterRuleStore.Import(At("empty.json")).Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void A_python_written_file_loads()
    {
        var path = At("python.json");
        File.WriteAllText(path, """
            {"rules": [{"categories": ["Walls"], "conditions": [{"filterable": true, "operator": "greater", "parameter": "Area", "unit": "m2", "value": 100.0}],
              "family": "Basic Wall", "id": "r-18f-0001", "match": "all", "name": "Big walls", "order": 0, "type": null}],
             "schema": 1, "version": "0.8.0"}
            """);
        var rule = Assert.Single(FilterRuleStore.Load(path));
        Assert.Equal("r-18f-0001", rule.Id);
        Assert.Equal(100.0, rule.Conditions[0].Value);
        Assert.Null(rule.TypeName);
        Assert.True(rule.MatchesElement("Basic Wall", "x", Make.Values(("Area", 1500.0))));
    }
}
