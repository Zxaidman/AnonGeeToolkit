using AnonGee.Core.Bulk;
using AnonGee.Core.Columns;
using AnonGee.Core.Results;
using AnonGee.Core.Text;
using AnonGee.Features.Essentials.RotateColumn;
using AnonGee.Revit.Documents;
using AnonGee.UI.Bulk;

namespace AnonGee.Features.Essentials.Tests;

internal sealed class FakeRotateColumns : IRotateColumnRepository
{
    public List<(NamedItem Item, ColumnState State)> Columns { get; } = [];

    public HashSet<long> Selected { get; } = [];

    public List<ColumnTurn> Applied { get; } = [];

    public Task<RotateColumnLoad> LoadAsync() => Task.FromResult(new RotateColumnLoad(
        FakeRepository.Model,
        Columns.Select(c => c.Item).ToList(),
        Columns.ToDictionary(c => c.Item.Id, c => c.State),
        Selected));

    public Task<OperationSummary> ApplyAsync(DocumentKey document, IReadOnlyCollection<ColumnTurn> turns)
    {
        Applied.AddRange(turns);
        return Task.FromResult(new OperationSummary(turns.Count(t => !t.IsUnchanged), 0));
    }
}

public class RotateColumnViewModelTests
{
    private static RotateColumnViewModel Create(FakeRotateColumns repo) =>
        new(repo, new BulkKindPicker(new MemorySettings(), "RotateColumn", [BulkKinds.Get(BulkKinds.Columns)], [BulkKinds.Columns]));

    private static FakeRotateColumns ThreeColumns()
    {
        var repo = new FakeRotateColumns();
        repo.Columns.Add((new NamedItem(1, "C1", "Level 1 · A-1"), new ColumnState(1, 0, 0, 0)));
        repo.Columns.Add((new NamedItem(2, "C2", "Level 1 · A-2"), new ColumnState(2, 10, 0, 90)));
        repo.Columns.Add((new NamedItem(3, "C3", "Level 2 · B-1"), new ColumnState(3, null, null, 0)));
        return repo;
    }

    [Fact]
    public async Task Starts_with_the_revit_selection_ticked_and_hides_the_kind_drop_down()
    {
        var repo = ThreeColumns();
        repo.Selected.Add(2);
        var vm = Create(repo);
        await vm.LoadCommand.ExecuteAsync(null);

        Assert.Equal([2L], vm.List.CheckedValues);
        Assert.False(vm.Picker.HasChoice);
    }

    [Fact]
    public async Task Set_to_previews_each_column_and_marks_those_already_there()
    {
        var repo = ThreeColumns();
        var vm = Create(repo);
        await vm.LoadCommand.ExecuteAsync(null);
        vm.List.SelectAllCommand.Execute(null);

        vm.Mode = RotationMode.SetTo;
        vm.Angle = "0";

        Assert.Equal(ChangeState.Unchanged, vm.Preview.Single(r => r.Id == 1).State);
        Assert.Equal(ChangeState.Change, vm.Preview.Single(r => r.Id == 2).State);
        Assert.Equal(ChangeState.Skip, vm.Preview.Single(r => r.Id == 3).State);

        await vm.ApplyCommand.ExecuteAsync(null);

        Assert.Contains(repo.Applied, t => t.Id == 2 && Math.Abs(t.TurnDegrees + 90) < 1e-9);
        Assert.Equal([1L, 2L, 3L], vm.List.CheckedValues.Order()); // Still ticked after Apply.
    }

    [Fact]
    public async Task A_bad_angle_blocks_apply_with_a_message()
    {
        var vm = Create(ThreeColumns());
        await vm.LoadCommand.ExecuteAsync(null);
        vm.List.SelectAllCommand.Execute(null);

        vm.Angle = "abc";

        Assert.Equal("Type the angle in degrees, such as 45 or -30.", vm.PreviewText);
        Assert.False(vm.ApplyCommand.CanExecute(null));
    }
}
