using AnonGee.Core.Links;

namespace AnonGee.Core.Tests.Links;

/// <summary>Builds <see cref="LinkInfo"/> rows for tests; every argument has a sensible default.</summary>
internal static class LinkTestData
{
    public static LinkInfo Link(
        string name = "Arch.rvt",
        LinkKind kind = LinkKind.Revit,
        LinkStatus status = LinkStatus.Loaded,
        string? path = null,
        bool nested = false,
        int instances = 1,
        int pinned = 0,
        int inView = 1,
        int hidden = 0,
        long id = 100) =>
        new(id, name, kind, status, path ?? $@"C:\Models\{name}", nested,
            Enumerable.Range(1, instances).Select(i => id * 10 + i).ToList(), pinned, inView, hidden);
}
