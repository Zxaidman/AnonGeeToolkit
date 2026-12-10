using AnonGee.Core.ParameterSync;
using static AnonGee.Core.Tests.ParameterSync.SyncTestData;

namespace AnonGee.Core.Tests.ParameterSync;

public class SyncDiffTests
{
    private static readonly DateTime Exported = new(2026, 12, 10, 9, 30, 0, DateTimeKind.Utc);

    private static Dictionary<string, IReadOnlyList<IReadOnlyList<string>>> Exported_book() =>
        AsRead(SyncWorkbookLayout.ToSheets(Table(), Exported));

    private static SyncPlan Compare(Dictionary<string, IReadOnlyList<IReadOnlyList<string>>> book, SyncTable model) =>
        SyncDiff.Compare(SyncWorkbookLayout.Parse(book), model with { Columns = SyncTestData.Columns });

    [Fact]
    public void An_untouched_workbook_changes_nothing()
    {
        var plan = Compare(Exported_book(), Table());

        Assert.Empty(plan.Changes);
        Assert.Equal(8, plan.Unchanged);
    }

    [Fact]
    public void An_edit_in_excel_becomes_a_change_with_its_write()
    {
        var book = Exported_book();
        Edit(book, 2, "Comments", "North wing");
        Edit(book, 3, "Fire Rated", "No");

        var plan = Compare(book, Table());

        Assert.Equal(2, plan.ChangeCount);
        var comment = plan.Changes[0];
        Assert.Equal((2, "uid-1", 101L, 101L, "North", "North wing"), (comment.SheetRow, comment.UniqueId, comment.ElementId, comment.TargetId, comment.Current, comment.New));
        Assert.Equal(new SyncWrite(SyncValueKind.Text, Text: "North wing"), comment.Write);
        Assert.Equal(new SyncWrite(SyncValueKind.YesNo, Whole: 0), plan.Changes[1].Write);
    }

    [Fact]
    public void An_edit_also_made_in_revit_since_the_export_is_a_conflict()
    {
        var book = Exported_book();
        Edit(book, 2, "Comments", "Excel says");

        var plan = Compare(book, Table(comments1: "Revit says"));

        var conflict = Assert.Single(plan.Changes);
        Assert.Equal(SyncChangeStatus.Conflict, conflict.Status);
        Assert.True(conflict.CanApply);
        Assert.Contains("North", conflict.Note, StringComparison.Ordinal);
    }

    [Fact]
    public void A_revit_edit_on_a_cell_left_alone_in_excel_is_kept()
    {
        var plan = Compare(Exported_book(), Table(comments1: "Revit says"));

        Assert.Empty(plan.Changes);
        Assert.Equal(1, plan.KeptFromModel);
    }

    [Fact]
    public void An_edit_already_in_the_model_is_not_written_again()
    {
        var book = Exported_book();
        Edit(book, 2, "Comments", "Same");

        Assert.Empty(Compare(book, Table(comments1: "Same")).Changes);
    }

    [Fact]
    public void Read_only_bad_values_and_missing_elements_are_problems()
    {
        var book = Exported_book();
        Edit(book, 2, "Area [m²]", "99");
        Edit(book, 3, "Fire Rated", "maybe");
        var model = Table();
        var gone = book["Walls"].ToList();
        gone.Add(["uid-9", "109", "Walls", "x", "", "", "", ""]);
        book["Walls"] = gone;

        var plan = Compare(book, model);

        Assert.Equal(
            [SyncChangeStatus.ReadOnly, SyncChangeStatus.Invalid, SyncChangeStatus.MissingElement],
            plan.Changes.Select(c => c.Status));
        Assert.All(plan.Changes, c => Assert.False(c.CanApply));
        Assert.Equal(3, plan.ProblemCount);
    }

    [Fact]
    public void A_type_parameter_is_written_once_when_rows_agree()
    {
        var book = Exported_book();
        Edit(book, 2, "Width (Type) [mm]", "250");
        Edit(book, 3, "Width (Type) [mm]", "250.0");

        var change = Assert.Single(Compare(book, Table()).Changes);

        Assert.Equal(900, change.TargetId); // The type, not the wall.
        Assert.Equal(250, change.Write!.Number);
        Assert.Contains("2 rows agree", change.Note, StringComparison.Ordinal);
    }

    [Fact]
    public void A_type_parameter_with_disagreeing_rows_is_refused()
    {
        var book = Exported_book();
        Edit(book, 2, "Width (Type) [mm]", "250");
        Edit(book, 3, "Width (Type) [mm]", "300");

        var plan = Compare(book, Table());

        Assert.Equal(2, plan.Changes.Count);
        Assert.All(plan.Changes, c => Assert.Equal(SyncChangeStatus.Invalid, c.Status));
        Assert.Contains("different values", plan.Changes[0].Note, StringComparison.Ordinal);
    }

    [Fact]
    public void Without_a_baseline_every_difference_is_a_change()
    {
        var book = Exported_book();
        book.Remove(SyncWorkbookLayout.BaselineSheet);

        var plan = Compare(book, Table(comments1: "Revit says"));

        var change = Assert.Single(plan.Changes);
        Assert.Equal(SyncChangeStatus.Change, change.Status);
        Assert.Equal("North", change.New);
    }

    [Fact]
    public void Warns_when_the_workbook_came_from_another_model()
    {
        var plan = Compare(Exported_book(), Table() with { ModelTitle = "Tower B" });

        Assert.Contains(plan.Warnings, w => w.Contains("Tower B", StringComparison.Ordinal));
    }

    [Fact]
    public void A_parameter_the_element_lacks_is_reported_only_when_edited()
    {
        var model = Table() with
        {
            Rows = Table().Rows.Select(r => r with { Cells = [SyncCell.Missing, .. r.Cells.Skip(1)] }).ToList(),
        };
        var book = Exported_book();

        Assert.DoesNotContain(Compare(book, model).Changes, c => c.Status == SyncChangeStatus.MissingParameter);
        Edit(book, 2, "Comments", "new");
        var plan = Compare(book, model);

        Assert.Contains(plan.Changes, c => c.Status == SyncChangeStatus.MissingParameter && c.SheetRow == 2);
    }
}
