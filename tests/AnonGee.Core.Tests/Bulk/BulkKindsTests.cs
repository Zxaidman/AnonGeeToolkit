using AnonGee.Core.Bulk;

namespace AnonGee.Core.Tests.Bulk;

public class BulkKindsTests
{
    [Fact]
    public void Keys_are_unique_and_keep_the_alpha_enum_names()
    {
        var keys = BulkKinds.All.Select(k => k.Key).ToList();

        Assert.Equal(keys.Count, keys.Distinct(StringComparer.Ordinal).Count());
        // Saved usage counts are keyed by these names; renaming one would reset users' ranking.
        foreach (var legacy in new[] { "Views", "Sheets", "Families", "FamilyTypes", "Levels", "Grids", "Rooms", "Materials",
                     "Filters", "ViewTemplates", "LinePatterns", "FillPatterns", "LineStyles", "Worksets", "Parameters" })
        {
            Assert.Contains(legacy, keys);
        }
    }

    [Fact]
    public void Every_kind_has_words_and_at_least_one_capability()
    {
        Assert.All(BulkKinds.All, k =>
        {
            Assert.False(string.IsNullOrWhiteSpace(k.Noun));
            Assert.False(string.IsNullOrWhiteSpace(k.Plural));
            Assert.False(string.IsNullOrWhiteSpace(k.Title));
            Assert.NotEqual(BulkCapabilities.None, k.Capabilities);
        });
    }

    [Fact]
    public void Worksets_rename_but_never_delete()
    {
        var worksets = BulkKinds.Get(BulkKinds.Worksets);

        Assert.True(worksets.Can(BulkCapabilities.Rename));
        Assert.False(worksets.Can(BulkCapabilities.Delete));
        Assert.DoesNotContain(worksets, BulkKinds.With(BulkCapabilities.Delete));
    }

    [Fact]
    public void Can_none_is_false() => Assert.False(BulkKinds.Get(BulkKinds.Views).Can(BulkCapabilities.None));

    [Fact]
    public void Get_unknown_key_throws() => Assert.Throws<KeyNotFoundException>(() => BulkKinds.Get("Nope"));
}

public class MostUsedRankingTests
{
    private static readonly IReadOnlyList<BulkKindInfo> Kinds = BulkKinds.With(BulkCapabilities.Rename);
    private static readonly string[] Defaults = [BulkKinds.Views, BulkKinds.Sheets, BulkKinds.FamilyTypes];

    [Fact]
    public void Without_history_the_defaults_come_first_in_their_order()
    {
        var ranked = MostUsedRanking.Rank(new Dictionary<string, int>(), Kinds, Defaults);

        Assert.Equal(Defaults, ranked.Take(3).Select(r => r.Info.Key));
        Assert.All(ranked.Take(3), r => Assert.True(r.IsFrequent));
        Assert.All(ranked.Skip(3), r => Assert.False(r.IsFrequent));
        Assert.Equal(Kinds.Count, ranked.Count);
    }

    [Fact]
    public void Most_used_kinds_move_up_and_defaults_fill_the_rest()
    {
        var uses = new Dictionary<string, int> { [BulkKinds.LineStyles] = 5, [BulkKinds.Levels] = 2 };

        var ranked = MostUsedRanking.Rank(uses, Kinds, Defaults);

        Assert.Equal([BulkKinds.LineStyles, BulkKinds.Levels, BulkKinds.Views], ranked.Take(3).Select(r => r.Info.Key));
    }

    [Fact]
    public void The_rest_keep_their_usual_order()
    {
        var ranked = MostUsedRanking.Rank(new Dictionary<string, int>(), Kinds, Defaults);
        var rest = ranked.Skip(3).Select(r => r.Info.Key).ToList();

        Assert.Equal(Kinds.Select(k => k.Key).Except(Defaults), rest);
    }

    [Fact]
    public void Unknown_keys_and_negative_counts_are_ignored()
    {
        var uses = new Dictionary<string, int> { ["Gone"] = 99, [BulkKinds.Grids] = -4 };

        var ranked = MostUsedRanking.Rank(uses, Kinds, Defaults);

        Assert.Equal(Defaults, ranked.Take(3).Select(r => r.Info.Key));
    }

    [Fact]
    public void Usage_record_counts_up()
    {
        var usage = new BulkUsage();
        usage.Record(BulkKinds.Views);
        usage.Record(BulkKinds.Views);

        Assert.Equal(2, usage.Uses[BulkKinds.Views]);
    }
}
