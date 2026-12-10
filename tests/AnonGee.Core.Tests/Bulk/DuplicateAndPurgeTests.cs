using AnonGee.Core.Bulk;
using AnonGee.Core.Bulk.Duplicate;
using AnonGee.Core.Bulk.Purge;
using AnonGee.Core.Text;

namespace AnonGee.Core.Tests.Bulk;

public class DuplicatePlanTests
{
    [Fact]
    public void Copies_skip_names_already_taken()
    {
        var steps = DuplicatePlan.Create(["Level 1", "Level 1 Copy 1"], [new NamedItem(5, "Level 1")], 2, DuplicatePlan.DefaultPattern);

        Assert.Equal(["Level 1 Copy 2", "Level 1 Copy 3"], steps.Select(s => s.NewName));
        Assert.Equal([1, 2], steps.Select(s => s.CopyNumber));
    }

    [Fact]
    public void Two_sources_never_get_the_same_name()
    {
        var steps = DuplicatePlan.Create([], [new NamedItem(1, "A"), new NamedItem(2, "a")], 1, "{name} Copy {n}");

        Assert.Equal(["A Copy 1", "a Copy 2"], steps.Select(s => s.NewName));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Fixed name")]
    public void Patterns_without_tokens_are_refused(string pattern)
    {
        Assert.NotNull(DuplicatePlan.PatternError(pattern));
        Assert.Throws<ArgumentException>(() => DuplicatePlan.Create([], [new NamedItem(1, "A")], 1, pattern));
    }

    [Fact]
    public void Copy_count_is_bounded() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => DuplicatePlan.Create([], [], 51, DuplicatePlan.DefaultPattern));
}

public class PurgePlanTests
{
    [Fact]
    public void Groups_follow_kind_order_with_other_last()
    {
        var candidates = new[]
        {
            new PurgeCandidate(1, "x", PurgePlan.OtherKey, ""),
            new PurgeCandidate(2, "Dashed", BulkKinds.LinePatterns, ""),
            new PurgeCandidate(3, "Old", BulkKinds.Families, ""),
            new PurgeCandidate(4, "Older", BulkKinds.Families, ""),
        };

        var groups = PurgePlan.Groups(candidates);

        Assert.Equal([BulkKinds.Families, BulkKinds.LinePatterns, PurgePlan.OtherKey], groups.Select(g => g.Key));
        Assert.Equal(2, groups[0].Count);
    }

    [Fact]
    public void Later_passes_are_explained()
    {
        var rows = PurgePlan.Preview([new PurgeCandidate(1, "Type", BulkKinds.FamilyTypes, "Door", Pass: 2)]);

        Assert.Equal("Unused once pass 1 is purged", rows.Single().Note);
    }

    [Fact]
    public void Preview_summary_counts_states()
    {
        var rows = new[]
        {
            new PreviewRow(1, "a", "", "", ChangeState.Change),
            new PreviewRow(2, "b", "", "", ChangeState.Skip),
            new PreviewRow(3, "c", "", "", ChangeState.Conflict),
            new PreviewRow(4, "d", "", "", ChangeState.Unchanged),
        };

        Assert.Equal("1 to change · 1 skipped · 1 conflict", PreviewSummary.Describe(rows));
    }
}
