using AnonGee.Core.Links;

namespace AnonGee.Core.Tests.Links;

public class LinkBatchResultTests
{
    [Fact]
    public void Describes_a_complete_batch()
    {
        var builder = new LinkBatchBuilder();
        builder.Done();
        builder.Done();

        var result = builder.Build();

        Assert.True(result.IsComplete);
        Assert.Equal("Reloaded 2 links", result.Describe("Reloaded"));
    }

    [Fact]
    public void Names_skipped_links_with_their_reasons()
    {
        var builder = new LinkBatchBuilder();
        builder.Done();
        builder.Skip("Arch.rvt", "file not found");

        Assert.Equal("Reloaded 1 link · skipped 1: Arch.rvt (file not found)", builder.Build().Describe("Reloaded"));
    }

    [Fact]
    public void Lists_at_most_the_first_few_names()
    {
        var result = new LinkBatchResult(0,
        [
            new LinkSkip("A", "x"), new LinkSkip("B", "x"), new LinkSkip("C", "x"), new LinkSkip("D", "x"), new LinkSkip("E", "x"),
        ]);

        Assert.Equal("Pinned 0 links · skipped 5: A (x), B (x) and 3 more", result.Describe("Pinned", maxNames: 2));
        Assert.False(result.IsComplete);
    }

    [Fact]
    public void Empty_result_has_nothing_skipped()
    {
        Assert.Equal("Unloaded 0 links", LinkBatchResult.Empty.Describe("Unloaded"));
    }
}
