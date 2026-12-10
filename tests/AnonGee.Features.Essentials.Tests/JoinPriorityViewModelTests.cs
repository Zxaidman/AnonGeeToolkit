using AnonGee.Core.Joins;
using AnonGee.Core.Results;
using AnonGee.Core.Settings;
using AnonGee.Features.Essentials.JoinPriority;
using AnonGee.Revit.Documents;
using AnonGee.UI.Dialogs;
using AnonGee.UI.Status;
using AnonGee.UI.Windows;

namespace AnonGee.Features.Essentials.Tests;

public class JoinPriorityViewModelTests
{
    private static readonly DocumentKey Model = new("Tower A", @"C:\Models\Tower A.rvt");

    [Fact]
    public async Task Load_restores_the_saved_order_and_appends_new_categories()
    {
        var settings = new MemorySettings();
        settings.Save(JoinPrioritySettings.Key, new JoinPrioritySettings { CategoryOrder = ["Walls", "Floors"] });
        var vm = new JoinPriorityViewModel(new FakeJoinRepository(), new ReportDialogs(), settings);

        await vm.LoadCommand.ExecuteAsync(null);

        Assert.Equal(["Walls", "Floors", "Structural Columns"], vm.Categories);
        Assert.Equal("2 elements · 3 joins", vm.Subtitle);
        Assert.True(vm.ApplyCommand.CanExecute(null));
    }

    [Fact]
    public async Task Move_up_and_down_reorder_the_highlighted_category()
    {
        var vm = new JoinPriorityViewModel(new FakeJoinRepository(), new ReportDialogs(), new MemorySettings());
        await vm.LoadCommand.ExecuteAsync(null);
        vm.SelectedIndex = 2;

        vm.MoveUpCommand.Execute(null);

        Assert.Equal(["Floors", "Walls", "Structural Columns"], vm.Categories);
        Assert.Equal(1, vm.SelectedIndex);
        vm.SelectedIndex = 0;
        Assert.False(vm.MoveUpCommand.CanExecute(null));
    }

    [Fact]
    public async Task Ticking_auto_join_adds_overlap_categories_and_unticking_removes_them()
    {
        var repo = new FakeJoinRepository();
        var vm = new JoinPriorityViewModel(repo, new ReportDialogs(), new MemorySettings());
        await vm.LoadCommand.ExecuteAsync(null);

        vm.AutoJoin = true;
        Assert.Equal("Roofs", vm.Categories[^1]);
        vm.AutoJoin = false;
        Assert.DoesNotContain("Roofs", vm.Categories);
        vm.AutoJoin = true;

        Assert.Equal(1, repo.DetectCalls); // Cached after the first search.
    }

    [Fact]
    public async Task Apply_sends_the_order_and_candidates_saves_settings_and_reports()
    {
        var repo = new FakeJoinRepository();
        var dialogs = new ReportDialogs();
        var settings = new MemorySettings();
        var vm = new JoinPriorityViewModel(repo, dialogs, settings);
        await vm.LoadCommand.ExecuteAsync(null);
        vm.AutoJoin = true;
        vm.RefreshEdges = true;

        await vm.ApplyCommand.ExecuteAsync(null);

        Assert.NotNull(repo.LastRequest);
        Assert.Equal(vm.Categories, repo.LastRequest!.Order);
        Assert.Single(repo.LastRequest.JoinCandidates);
        Assert.True(repo.LastRequest.RefreshEdges);
        Assert.Single(dialogs.Reports);
        Assert.Equal(StatusKind.Success, vm.Status.Kind);
        var saved = settings.Load<JoinPrioritySettings>(JoinPrioritySettings.Key);
        Assert.True(saved.AutoJoin);
        Assert.Contains("Roofs", saved.CategoryOrder);
    }

    [Fact]
    public async Task A_model_switch_clears_the_list()
    {
        var repo = new FakeJoinRepository();
        var vm = new JoinPriorityViewModel(repo, new ReportDialogs(), new MemorySettings());
        await vm.LoadCommand.ExecuteAsync(null);
        repo.ActiveModel = Model with { Title = "Other" };

        await vm.ApplyCommand.ExecuteAsync(null);

        Assert.Empty(vm.Categories);
        Assert.Equal(StatusKind.Error, vm.Status.Kind);
        Assert.False(vm.ApplyCommand.CanExecute(null));
    }

    [Fact]
    public async Task Nothing_picked_shows_an_error()
    {
        var vm = new JoinPriorityViewModel(new FakeJoinRepository { PickNothing = true }, new ReportDialogs(), new MemorySettings());

        await vm.LoadCommand.ExecuteAsync(null);

        Assert.Equal(StatusKind.Error, vm.Status.Kind);
        Assert.False(vm.ApplyCommand.CanExecute(null));
    }

    private sealed class FakeJoinRepository : IJoinPriorityRepository
    {
        public bool PickNothing { get; init; }

        public DocumentKey ActiveModel { get; set; } = Model;

        public int DetectCalls { get; private set; }

        public JoinPriorityRequest? LastRequest { get; private set; }

        public Task<JoinSelection?> LoadAsync(IReadOnlyList<long>? elementIds) =>
            Task.FromResult(PickNothing
                ? null
                : new JoinSelection(ActiveModel, [1, 2], ["Floors", "Walls", "Structural Columns"], 3, TimeSpan.Zero));

        public Task<OverlapScan> DetectOverlapsAsync(DocumentKey document, IReadOnlyList<long> elementIds)
        {
            DetectCalls++;
            return Task.FromResult(new OverlapScan([new ElementPair(1, 9)], ["Roofs", "Walls"], TimeSpan.Zero));
        }

        public Task<JoinPriorityOutcome> ApplyAsync(DocumentKey document, IReadOnlyList<long> elementIds, JoinPriorityRequest request)
        {
            if (document != ActiveModel)
            {
                throw new ModelChangedException();
            }

            LastRequest = request;
            return Task.FromResult(new JoinPriorityOutcome { Switched = 2, AlreadyCorrect = 1 });
        }
    }
}

/// <summary>Settings kept in memory.</summary>
internal sealed class MemorySettings : ISettingsStore
{
    private readonly Dictionary<string, object> _values = [];

    public T Load<T>(string key)
        where T : class, new() =>
        _values.TryGetValue(key, out var value) ? (T)value : new T();

    public void Save<T>(string key, T settings)
        where T : class =>
        _values[key] = settings;
}

/// <summary>Records reports and answers save dialogs with a fixed path.</summary>
internal sealed class ReportDialogs(string? savePath = null) : IDialogService
{
    public List<RunReport> Reports { get; } = [];

    public void ShowReport(RunReport report) => Reports.Add(report);

    public string? SaveFile(string title, string filter, string defaultFileName, string? initialDirectory = null) => savePath;

    public void Alert(string title, string message, MessageKind kind = MessageKind.Info) => throw new NotSupportedException();

    public bool Confirm(string title, string message, string confirmText = "OK", MessageKind kind = MessageKind.Info) => throw new NotSupportedException();

    public bool ConfirmWarning(string title, string message) => throw new NotSupportedException();

    public int Choose(string title, string message, IReadOnlyList<string> options) => throw new NotSupportedException();

    public IReadOnlyList<T>? Pick<T>(PickListRequest<T> request) => throw new NotSupportedException();

    public string? OpenFile(string title, string filter, string? initialDirectory = null) => throw new NotSupportedException();

    public string? PickFolder(string title, string? initialDirectory = null) => throw new NotSupportedException();
}
