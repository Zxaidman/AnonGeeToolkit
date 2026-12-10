using AnonGee.Core.Links;
using AnonGee.Core.Results;
using AnonGee.Features.Essentials.LinkManager;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Views;
using AnonGee.UI.Dialogs;
using AnonGee.UI.Windows;

namespace AnonGee.Features.Essentials.Tests;

/// <summary>An in-memory model with a few links; applies actions using the real <see cref="LinkRules"/>.</summary>
internal sealed class FakeLinkRepository : ILinkRepository
{
    public static readonly DocumentKey Model = new("Tower A", @"C:\Models\Tower A.rvt");

    public FakeLinkRepository(params LinkInfo[] links) => Links = [.. links];

    public List<LinkInfo> Links { get; }

    public DocumentKey ActiveModel { get; set; } = Model;

    public bool IsWorkshared { get; set; }

    public LinksCategoryState Category { get; set; } = new(true, false, null);

    public List<(LinkAction Action, IReadOnlyCollection<long> Ids)> Runs { get; } = [];

    public List<(long Id, string Path)> ReloadsFrom { get; } = [];

    public List<(bool Hidden, ViewTemplateFix Fix)> CategoryChanges { get; } = [];

    public Task<LinkSnapshot> LoadAsync() =>
        Task.FromResult(new LinkSnapshot(ActiveModel, IsWorkshared, "Level 1", Category, Links.ToList()));

    public Task<LinkBatchResult> RunAsync(LinkAction action, DocumentKey document, IReadOnlyCollection<long> typeIds)
    {
        Check(document);
        Runs.Add((action, typeIds));
        var batch = new LinkBatchBuilder();
        foreach (var id in typeIds)
        {
            var index = Links.FindIndex(l => l.TypeId == id);
            var link = Links[index];
            if (LinkRules.WhyNot(action, link, IsWorkshared) is { } reason)
            {
                batch.Skip(link.Name, reason);
                continue;
            }

            Links[index] = action switch
            {
                LinkAction.Pin => link with { PinnedCount = link.InstanceCount },
                LinkAction.Unpin => link with { PinnedCount = 0 },
                LinkAction.Hide => link with { HiddenInViewCount = link.InViewCount },
                LinkAction.Show => link with { HiddenInViewCount = 0 },
                LinkAction.Unload => link with { Status = LinkStatus.Unloaded },
                LinkAction.UnloadForMe => link with { Status = LinkStatus.UnloadedForMe },
                _ => link with { Status = LinkStatus.Loaded },
            };
            batch.Done();
        }

        return Task.FromResult(batch.Build());
    }

    public Task<LinkBatchResult> ReloadFromAsync(DocumentKey document, long typeId, string path)
    {
        Check(document);
        ReloadsFrom.Add((typeId, path));
        var index = Links.FindIndex(l => l.TypeId == typeId);
        Links[index] = Links[index] with { Path = path, Status = LinkStatus.Loaded };
        return Task.FromResult(new LinkBatchResult(1, []));
    }

    public Task SetLinksCategoryHiddenAsync(DocumentKey document, bool hidden, ViewTemplateFix fix)
    {
        Check(document);
        CategoryChanges.Add((hidden, fix));
        Category = new LinksCategoryState(true, hidden, fix == ViewTemplateFix.None ? Category.ControllingTemplate : null);
        return Task.CompletedTask;
    }

    private void Check(DocumentKey document)
    {
        if (document != ActiveModel)
        {
            throw new ModelChangedException();
        }
    }
}

/// <summary>Scripted answers for the dialogs Link Manager shows.</summary>
internal sealed class ScriptedDialogs : IDialogService
{
    public bool ConfirmAnswer { get; set; } = true;

    public int ChooseAnswer { get; set; } = -1;

    public string? OpenFileAnswer { get; set; }

    public List<string> Warnings { get; } = [];

    public List<string> Choices { get; } = [];

    public bool ConfirmWarning(string title, string message)
    {
        Warnings.Add(message);
        return ConfirmAnswer;
    }

    public int Choose(string title, string message, IReadOnlyList<string> options)
    {
        Choices.Add(message);
        return ChooseAnswer;
    }

    public string? OpenFile(string title, string filter, string? initialDirectory = null) => OpenFileAnswer;

    public bool Confirm(string title, string message, string confirmText = "OK", MessageKind kind = MessageKind.Info) => throw new NotSupportedException();

    public void Alert(string title, string message, MessageKind kind = MessageKind.Info) => throw new NotSupportedException();

    public IReadOnlyList<T>? Pick<T>(PickListRequest<T> request) => throw new NotSupportedException();

    public void ShowReport(RunReport report) => throw new NotSupportedException();

    public string? SaveFile(string title, string filter, string defaultFileName, string? initialDirectory = null) => throw new NotSupportedException();

    public string? PickFolder(string title, string? initialDirectory = null) => throw new NotSupportedException();
}
