using AnonGee.Core.Levels;

namespace AnonGee.Core.Tests.Levels;

// Ported from tests/test_autolevel.py (PlanTests, GapEditingTests, ValidationTests,
// OperationTests, EndToEndTests, HistoryTests, and the plan half of ProhibitedCharacterTests).

internal static class Plans
{
    public static LevelPlan Sample() => new LevelPlan().LoadExisting([
        new ExistingLevel(101, "Level 1", 0.0, Elements: 40),
        new ExistingLevel(102, "Level 2", 3500.0, Elements: 12),
    ]);

    public static LevelPlan Of(params (long Id, string Name, double Elevation)[] levels) =>
        new LevelPlan().LoadExisting(levels.Select(l => new ExistingLevel(l.Id, l.Name, l.Elevation)));

    public static List<long> Elevations(LevelPlan plan) => plan.Rows.Select(r => (long)Math.Round(r.ElevationMm)).ToList();

    public static List<string> Names(LevelPlan plan) => plan.Rows.Select(r => r.Name).ToList();

    public static IReadOnlyList<ElevationCandidate> Detect(params string[] lines) =>
        [.. ElevationDetector.Detect(lines.Select(l => new TextEntry(l, "test"))).Candidates];
}

public sealed class LevelPlanTests
{
    [Fact]
    public void Loading_sorts_and_marks_everything_existing()
    {
        var plan = Plans.Sample();
        Assert.Equal(["Level 1", "Level 2"], Plans.Names(plan));
        Assert.All(plan.Rows, r => Assert.Equal(LevelState.Existing, r.State));
    }

    [Fact]
    public void A_detected_level_on_an_existing_one_is_a_match_not_a_duplicate()
    {
        var plan = Plans.Sample();
        var (created, matched, renamed) = plan.AddCandidates(Plans.Detect("SECOND FLOOR FFL +3.500"));
        Assert.Equal((0, 1, 1), (created, matched, renamed));
        Assert.Equal(2, plan.Rows.Count);
        Assert.Equal(LevelState.Rename, plan.Rows[1].State);
    }

    [Fact]
    public void A_detected_level_off_the_stack_is_created()
    {
        var plan = Plans.Sample();
        var (created, matched, _) = plan.AddCandidates(Plans.Detect("THIRD FLOOR FFL +7.000"));
        Assert.Equal((1, 0), (created, matched));
        Assert.Equal(LevelState.New, plan.Rows[^1].State);
        Assert.Equal(7000.0, plan.Rows[^1].ElevationMm, 6);
    }

    [Fact]
    public void Matching_respects_the_tolerance()
    {
        var candidates = Plans.Detect("FFL +3.520"); // 20 mm off
        var (created, matched, _) = Plans.Sample().AddCandidates(candidates, toleranceMm: 25.0);
        Assert.Equal((0, 1), (created, matched));
        (created, matched, _) = Plans.Sample().AddCandidates(Plans.Detect("FFL +3.520"), toleranceMm: 5.0);
        Assert.Equal((1, 0), (created, matched));
    }

    [Fact]
    public void A_nameless_detection_is_named_by_its_elevation()
    {
        var plan = Plans.Sample();
        plan.AddCandidates(Plans.Detect("+7.000"));
        Assert.Equal("+7.000", plan.Rows[^1].Name);
    }

    [Fact]
    public void Generate_follows_the_models_own_naming()
    {
        var plan = Plans.Sample();
        var (count, note) = plan.Generate(2, heightMm: 3500.0);
        Assert.Equal(2, count);
        Assert.Equal(["Level 1", "Level 2", "Level 3", "Level 4"], Plans.Names(plan));
        Assert.Equal(10500.0, plan.Rows[^1].ElevationMm, 6);
        Assert.Contains("continues", note, StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_falls_back_to_the_template()
    {
        var plan = Plans.Of((1, "Ground", 0.0));
        var (count, note) = plan.Generate(2, heightMm: 3000.0, followModel: true, template: "FL {nn}");
        Assert.Equal(2, count);
        Assert.Contains("no naming pattern", note, StringComparison.Ordinal);
        Assert.Equal(["FL 01", "FL 02"], Plans.Names(plan).Skip(1));
    }

    [Fact]
    public void Generated_names_never_collide()
    {
        var plan = Plans.Of((1, "FL 01", 0.0));
        plan.Generate(1, followModel: false, template: "FL {nn}", startIndex: 1);
        Assert.Equal("FL 01 (2)", plan.Rows[^1].Name);
    }

    [Fact]
    public void The_preview_names_are_the_names_generate_gives()
    {
        var plan = Plans.Of((1, "FL 03", 0.0), (2, "Roof", 3000.0));
        var (preview, _) = plan.ProposeNames(2, 3000.0, 3000.0, followModel: false, template: "FL {nn}");
        plan.Generate(2, followModel: false, template: "FL {nn}");
        Assert.Equal(preview, Plans.Names(plan).Skip(2));
        Assert.Equal(["FL 04", "FL 05"], preview);
    }

    [Fact]
    public void Renaming_rejects_a_duplicate()
    {
        var plan = Plans.Sample();
        var (ok, message) = plan.Rename(plan.Rows[0], "Level 2");
        Assert.False(ok);
        Assert.Contains("already taken", message, StringComparison.Ordinal);
        Assert.Equal("Level 1", plan.Rows[0].Name);
    }

    [Fact]
    public void Renaming_rejects_an_empty_name() => Assert.False(Plans.Sample().Rename(Plans.Sample().Rows[0], "   ").Ok);

    [Fact]
    public void A_typed_name_with_a_forbidden_character_is_rejected()
    {
        var plan = Plans.Sample();
        var (ok, message) = plan.Rename(plan.Rows[0], "Level {1}");
        Assert.False(ok);
        Assert.Contains("won't accept", message, StringComparison.Ordinal);
        Assert.Equal("Level 1", plan.Rows[0].Name);
    }

    [Fact]
    public void Moving_one_level_leaves_the_others_alone()
    {
        var plan = Plans.Sample();
        Assert.True(plan.SetElevation(plan.Rows[1], "4000").Ok);
        Assert.Equal(0.0, plan.Rows[0].ElevationMm);
        Assert.Equal(LevelState.Move, plan.Rows[1].State);
    }

    [Fact]
    public void An_unreadable_elevation_is_refused() => Assert.False(Plans.Sample().SetElevation(Plans.Sample().Rows[1], "high").Ok);

    [Fact]
    public void Push_above_carries_the_stack()
    {
        var plan = Plans.Sample();
        plan.Generate(1, heightMm: 3500.0); // 0, 3500, 7000
        Assert.True(plan.SetElevation(plan.Rows[1], 4000.0, pushAbove: true).Ok);
        Assert.Equal([0, 4000, 7500], Plans.Elevations(plan));
    }

    [Fact]
    public void Respace_makes_the_whole_stack_uniform()
    {
        var plan = Plans.Of((1, "A", 0.0), (2, "B", 3300.0), (3, "C", 6100.0));
        Assert.Equal(2, plan.Respace(3000.0));
        Assert.Equal([0, 3000, 6000], Plans.Elevations(plan));
    }

    [Fact]
    public void Respace_only_touches_the_rows_it_is_given()
    {
        var plan = Plans.Of((1, "A", 0.0), (2, "B", 3300.0), (3, "C", 6100.0), (4, "D", 9900.0));
        Assert.Equal(1, plan.Respace(3000.0, [plan.Rows[1], plan.Rows[2]]));
        Assert.Equal([0, 3300, 6300, 9900], Plans.Elevations(plan));
    }

    [Fact]
    public void Respace_leaves_the_lowest_ticked_row_where_it_is()
    {
        var plan = Plans.Of((1, "A", 0.0), (2, "B", 4000.0), (3, "C", 6100.0));
        plan.Respace(2500.0, [plan.Rows[2], plan.Rows[1]]); // order given is ignored
        Assert.Equal([0, 4000, 6500], Plans.Elevations(plan));
    }

    [Fact]
    public void Respace_needs_two_rows_to_mean_anything()
    {
        var plan = Plans.Sample();
        Assert.Equal(0, plan.Respace(3000.0, [plan.Rows[0]]));
        Assert.Equal(0, plan.Respace(3000.0, []));
    }

    [Fact]
    public void Batch_rename_applies_and_reports_collisions()
    {
        var plan = Plans.Sample();
        var (changed, collisions) = plan.BatchRename(plan.Rows, new RenameRule(Prefix: "B-"));
        Assert.Equal(2, changed);
        Assert.Empty(collisions);
        Assert.Equal(["B-Level 1", "B-Level 2"], Plans.Names(plan));
    }

    [Fact]
    public void Batch_rename_by_template()
    {
        var plan = Plans.Sample();
        var (changed, _) = plan.BatchRename(plan.Rows, new RenameRule(UseTemplate: true, Template: "L{nn}", StartIndex: 1));
        Assert.Equal(2, changed);
        Assert.Equal(["L01", "L02"], Plans.Names(plan));
    }

    [Fact]
    public void Batch_rename_reports_a_collision_instead_of_making_one()
    {
        var plan = Plans.Sample();
        var (changed, collisions) = plan.BatchRename([plan.Rows[0]], new RenameRule(Find: "1", Replace: "2"));
        Assert.Equal(0, changed);
        Assert.Equal(["Level 2"], collisions);
    }

    [Fact]
    public void Batch_rename_will_not_stage_an_impossible_name()
    {
        var plan = Plans.Sample();
        var (changed, collisions) = plan.BatchRename(plan.Rows, new RenameRule(Prefix: "{"));
        Assert.Equal(0, changed);
        Assert.Equal(2, collisions.Count);
    }

    [Fact]
    public void Deleting_a_new_row_just_drops_it()
    {
        var plan = Plans.Sample();
        plan.Generate(1);
        plan.MarkDelete([plan.Rows[^1]]);
        Assert.Equal(2, plan.Rows.Count);
    }

    [Fact]
    public void Deleting_an_existing_row_stages_it()
    {
        var plan = Plans.Sample();
        plan.MarkDelete([plan.Rows[1]]);
        Assert.Equal(LevelState.Delete, plan.Rows[1].State);
        Assert.Single(plan.LiveRows());
    }

    [Fact]
    public void Undoing_a_delete_restores_the_row()
    {
        var plan = Plans.Sample();
        plan.MarkDelete([plan.Rows[1]]);
        plan.MarkDelete([plan.Rows[1]], deleted: false);
        Assert.Equal(LevelState.Existing, plan.Rows[1].State);
    }

    [Fact]
    public void Reset_drops_proposals_and_edits()
    {
        var plan = Plans.Sample();
        plan.Generate(2);
        plan.Rename(plan.Rows[0], "Renamed");
        plan.RemoveProposed();
        Assert.Equal(["Level 1", "Level 2"], Plans.Names(plan));
        Assert.All(plan.Rows, r => Assert.Equal(LevelState.Existing, r.State));
    }

    [Fact]
    public void Detected_names_are_sanitized_on_the_way_in()
    {
        // A stray brace on a drawing must not become a name that fails.
        var plan = Plans.Of((1, "Level 1", 0.0));
        plan.AddCandidates(Plans.Detect("{TERRACE} LVL +7.000"));
        Assert.All(plan.Rows, r => Assert.True(LevelNaming.IsValidName(r.Name).Ok, r.Name));
        plan.Validate();
        Assert.False(plan.HasBlockingIssues);
    }

    [Fact]
    public void A_section_sheet_becomes_a_change_set()
    {
        var plan = Plans.Of((1, "Level 1", 0.0));
        var result = ElevationDetector.Detect([
            new TextEntry("PLINTH LVL ±0.00", Y: 0.0), new TextEntry("GF FFL +3.500", Y: 35.0),
            new TextEntry("1ST FLOOR FFL +7.000", Y: 70.0), new TextEntry("2ND FLOOR FFL +10.500", Y: 105.0),
            new TextEntry("C1 300x600", Y: 20.0), new TextEntry("SCALE 1:100", Y: -30.0)]);
        var (created, matched, _) = plan.AddCandidates(result.Candidates);
        Assert.Equal((3, 1), (created, matched));
        plan.RefreshDisplay();
        var changes = plan.ToChangeSet();
        Assert.Equal([3500L, 7000L, 10500L], changes.Creates.Select(c => (long)Math.Round(c.ElevationMm)));
        Assert.False(plan.HasBlockingIssues);
    }
}

public sealed class GapEditingTests
{
    private static LevelPlan Storeys() =>
        Plans.Of((1, "Level 1", 4000.0), (2, "Level 2", 7000.0), (3, "Level 3", 10000.0), (4, "Level 4", 13000.0));

    [Fact]
    public void The_reported_case()
    {
        // Level 2 7000 -> 8000 with 3000 above it takes Level 3 to 11000.
        var plan = Storeys();
        Assert.True(plan.SetGapBelow(plan.Rows[1], 4000.0).Ok);
        Assert.Equal([4000, 8000, 11000, 14000], Plans.Elevations(plan));
    }

    [Fact]
    public void Every_other_storey_height_is_preserved()
    {
        var plan = Storeys();
        plan.SetGapBelow(plan.Rows[1], 5500.0);
        var e = Plans.Elevations(plan);
        Assert.Equal([5500, 3000, 3000], e.Zip(e.Skip(1), (a, b) => b - a));
    }

    [Fact]
    public void Shrinking_a_gap_pulls_the_stack_down()
    {
        var plan = Storeys();
        plan.SetGapBelow(plan.Rows[1], 2000.0);
        Assert.Equal([4000, 6000, 9000, 12000], Plans.Elevations(plan));
    }

    [Fact]
    public void The_lowest_level_has_no_gap_to_edit()
    {
        var plan = Storeys();
        var (ok, message) = plan.SetGapBelow(plan.Rows[0], 1000.0);
        Assert.False(ok);
        Assert.Contains("lowest level", message, StringComparison.Ordinal);
        Assert.Equal([4000, 7000, 10000, 13000], Plans.Elevations(plan));
    }

    [Theory]
    [InlineData("+3000", 3000)]
    [InlineData("3000", 3000)]
    [InlineData("3.5 m", 3500)]
    [InlineData("4000", 4000)]
    public void It_accepts_what_the_cell_shows_and_what_a_user_types(string typed, long expected)
    {
        var plan = Storeys();
        Assert.True(plan.SetGapBelow(plan.Rows[1], typed).Ok);
        Assert.Equal(expected, (long)Math.Round(plan.Rows[1].ElevationMm - plan.Rows[0].ElevationMm));
    }

    [Fact]
    public void Nonsense_is_refused_and_nothing_moves()
    {
        var plan = Storeys();
        var (ok, message) = plan.SetGapBelow(plan.Rows[1], "base");
        Assert.False(ok);
        Assert.Contains("Couldn't read", message, StringComparison.Ordinal);
        Assert.Equal([4000, 7000, 10000, 13000], Plans.Elevations(plan));
    }

    [Fact]
    public void The_same_gap_changes_nothing()
    {
        var plan = Storeys();
        Assert.True(plan.SetGapBelow(plan.Rows[1], 3000.0).Ok);
        Assert.All(plan.Rows, r => Assert.Equal(LevelState.Existing, r.State));
    }

    [Fact]
    public void Moved_rows_are_staged_as_moves()
    {
        var plan = Storeys();
        plan.SetGapBelow(plan.Rows[1], 4000.0);
        Assert.Equal(LevelState.Existing, plan.Rows[0].State);
        Assert.All(plan.Rows.Skip(1), r => Assert.Equal(LevelState.Move, r.State));
        Assert.Equal(3, plan.ToChangeSet().Moves.Count);
    }

    [Fact]
    public void The_delta_column_shows_what_you_would_type_back()
    {
        var plan = Storeys();
        plan.RefreshDisplay();
        Assert.Equal("base", plan.Rows[0].DeltaText);
        Assert.Equal("+3000", plan.Rows[1].DeltaText);
        plan.SetGapBelow(plan.Rows[1], plan.Rows[1].DeltaText);
        Assert.Equal([4000, 7000, 10000, 13000], Plans.Elevations(plan));
    }

    [Fact]
    public void A_gap_edit_can_be_undone_in_one_step()
    {
        var plan = Storeys();
        plan.Checkpoint("set the gap");
        plan.SetGapBelow(plan.Rows[1], 4000.0);
        plan.Undo();
        Assert.Equal([4000, 7000, 10000, 13000], Plans.Elevations(plan));
    }
}

public sealed class PlanValidationTests
{
    [Fact]
    public void Duplicate_names_are_an_error()
    {
        var plan = Plans.Sample();
        plan.Rows[1].Name = "Level 1";
        var issues = plan.Validate();
        Assert.True(plan.HasBlockingIssues);
        Assert.Contains(issues, i => i.Message.Contains("Duplicate", StringComparison.Ordinal));
    }

    [Fact]
    public void Levels_stacked_on_top_of_each_other_are_a_warning()
    {
        var plan = Plans.Sample();
        plan.Rows[1].ElevationMm = 50.0;
        var issues = plan.Validate();
        Assert.False(plan.HasBlockingIssues);
        Assert.Contains(issues, i => !i.IsError);
    }

    [Fact]
    public void Deleting_a_populated_level_warns()
    {
        var plan = Plans.Sample();
        plan.MarkDelete([plan.Rows[0]]); // 40 hosted elements
        Assert.Contains(plan.Validate(), i => i.Message.Contains("hosted", StringComparison.Ordinal));
    }

    [Fact]
    public void A_forbidden_character_blocks_apply()
    {
        var plan = Plans.Sample();
        plan.Rows[0].Name = "Level;1"; // smuggled past Rename()
        plan.Validate();
        Assert.True(plan.HasBlockingIssues);
    }

    [Fact]
    public void Display_strings_are_filled_in()
    {
        var plan = Plans.Sample();
        plan.Generate(1, heightMm: 3500.0);
        plan.RefreshDisplay();
        Assert.Equal("base", plan.Rows[0].DeltaText);
        Assert.Equal("+3500", plan.Rows[1].DeltaText);
        Assert.Equal("New", plan.Rows[2].StateText);
        Assert.Equal("40", plan.Rows[0].CountText);
        Assert.Equal("—", plan.Rows[2].ConfidenceText);
        Assert.Equal(ConfidenceBand.None, plan.Rows[2].ConfidenceBand);
    }

    [Fact]
    public void Display_uses_the_projects_own_formatter()
    {
        var plan = Plans.Sample();
        plan.RefreshDisplay(mm => (mm / 1000.0).ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + " m");
        Assert.Equal("3.50 m", plan.Rows[1].ProjectText);
    }

    [Fact]
    public void Notes_say_what_changed()
    {
        var plan = Plans.Sample();
        plan.Rename(plan.Rows[0], "Ground");
        plan.SetElevation(plan.Rows[1], 3600.0);
        plan.RefreshDisplay();
        Assert.Equal("was \"Level 1\"", plan.Rows[0].NoteText);
        Assert.Equal("was 3500 mm", plan.Rows[1].NoteText);
    }
}

public sealed class ChangeSetTests
{
    [Fact]
    public void A_clean_plan_asks_for_nothing() => Assert.True(Plans.Sample().ToChangeSet().IsEmpty);

    [Fact]
    public void Every_kind_of_change_is_carried_across()
    {
        var plan = Plans.Sample();
        plan.Generate(1, heightMm: 3500.0);
        plan.Rename(plan.Rows[0], "Ground");
        plan.SetElevation(plan.Rows[1], 3600.0);
        plan.MarkDelete([plan.Rows[1]]);
        var changes = plan.ToChangeSet(createViews: true, viewTypeIds: [9]);
        Assert.Single(changes.Creates);
        Assert.Equal("Ground", changes.Renames[0].Name);
        Assert.Equal(102, changes.Deletes[0].Id);
        Assert.Empty(changes.Moves); // deleted rows don't move
        Assert.True(changes.CreateViews);
        Assert.Equal([9L], changes.ViewTypeIds);
    }

    [Fact]
    public void A_rename_and_a_move_on_one_level_produce_both()
    {
        var plan = Plans.Sample();
        plan.Rename(plan.Rows[1], "Upper");
        plan.SetElevation(plan.Rows[1], 4000.0);
        var changes = plan.ToChangeSet();
        Assert.Single(changes.Renames);
        Assert.Single(changes.Moves);
        Assert.Equal(LevelState.Edit, plan.Rows[1].State);
    }

    [Fact]
    public void The_summary_counts_pending_changes()
    {
        var plan = Plans.Sample();
        plan.Generate(2);
        plan.Rename(plan.Rows[0], "Ground");
        var counts = plan.Summary();
        Assert.Equal(2, counts.New);
        Assert.Equal(1, counts.Rename);
        Assert.Equal(3, counts.Changes);
    }
}

public sealed class PlanHistoryTests
{
    [Fact]
    public void A_fresh_plan_has_nothing_to_undo()
    {
        var plan = Plans.Sample();
        Assert.Null(plan.UndoLabel);
        Assert.Null(plan.RedoLabel);
        Assert.Null(plan.Undo());
        Assert.Null(plan.Redo());
    }

    [Fact]
    public void Undo_puts_a_rename_back_and_redo_puts_it_back_again()
    {
        var plan = Plans.Sample();
        plan.Checkpoint("rename");
        plan.Rename(plan.Rows[0], "Ground");
        Assert.Equal("rename", plan.Undo());
        Assert.Equal("Level 1", plan.Rows[0].Name);
        Assert.Equal(LevelState.Existing, plan.Rows[0].State);
        Assert.Equal("rename", plan.Redo());
        Assert.Equal("Ground", plan.Rows[0].Name);
        Assert.Equal(LevelState.Rename, plan.Rows[0].State);
    }

    [Fact]
    public void Undo_removes_levels_that_were_added()
    {
        var plan = Plans.Sample();
        plan.Checkpoint("add levels");
        plan.Generate(3);
        Assert.Equal(5, plan.Rows.Count);
        plan.Undo();
        Assert.Equal(2, plan.Rows.Count);
        plan.Redo();
        Assert.Equal(5, plan.Rows.Count);
    }

    [Fact]
    public void Undo_restores_a_moved_elevation_and_its_state()
    {
        var plan = Plans.Sample();
        plan.Checkpoint("move");
        plan.SetElevation(plan.Rows[1], 4000.0);
        plan.Undo();
        Assert.Equal(3500.0, plan.Rows[1].ElevationMm);
        Assert.Equal(LevelState.Existing, plan.Rows[1].State);
    }

    [Fact]
    public void Undo_brings_back_a_level_marked_for_delete()
    {
        var plan = Plans.Sample();
        plan.Checkpoint("delete");
        plan.MarkDelete([plan.Rows[1]]);
        plan.Undo();
        Assert.Equal(LevelState.Existing, plan.Rows[1].State);
    }

    [Fact]
    public void Several_steps_unwind_in_order()
    {
        var plan = Plans.Sample();
        plan.Checkpoint("first");
        plan.Rename(plan.Rows[0], "A");
        plan.Checkpoint("second");
        plan.Rename(plan.Rows[0], "B");
        plan.Checkpoint("third");
        plan.Rename(plan.Rows[0], "C");
        Assert.Equal("third", plan.Undo());
        Assert.Equal("B", plan.Rows[0].Name);
        Assert.Equal("second", plan.Undo());
        Assert.Equal("A", plan.Rows[0].Name);
        Assert.Equal("first", plan.Undo());
        Assert.Equal("Level 1", plan.Rows[0].Name);
        Assert.Null(plan.Undo());
    }

    [Fact]
    public void A_new_change_clears_the_redo_trail()
    {
        var plan = Plans.Sample();
        plan.Checkpoint("one");
        plan.Rename(plan.Rows[0], "A");
        plan.Undo();
        Assert.NotNull(plan.RedoLabel);
        plan.Checkpoint("two");
        Assert.Null(plan.RedoLabel);
    }

    [Fact]
    public void A_dropped_checkpoint_leaves_no_step()
    {
        var plan = Plans.Sample();
        plan.Checkpoint("nothing happened");
        plan.DropCheckpoint();
        Assert.Null(plan.UndoLabel);
    }

    [Fact]
    public void A_checkpoint_that_guarded_nothing_is_dropped()
    {
        // Typing a cell's own value back must not leave a dead undo step.
        var plan = Plans.Sample();
        plan.Checkpoint("rename");
        plan.Rename(plan.Rows[0], "Level 1");
        Assert.True(plan.DropCheckpointIfUnchanged());
        Assert.Null(plan.UndoLabel);
    }

    [Fact]
    public void A_checkpoint_that_guarded_a_real_change_is_kept()
    {
        var plan = Plans.Sample();
        plan.Checkpoint("rename");
        plan.Rename(plan.Rows[0], "Ground");
        Assert.False(plan.DropCheckpointIfUnchanged());
        Assert.Equal("rename", plan.UndoLabel);
    }

    [Fact]
    public void The_history_is_bounded()
    {
        var plan = Plans.Sample();
        for (var i = 0; i < LevelPlan.HistoryDepth + 25; i++)
        {
            plan.Checkpoint($"step {i}");
        }

        Assert.Equal(LevelPlan.HistoryDepth, plan.UndoDepth);
        Assert.Equal($"step {LevelPlan.HistoryDepth + 24}", plan.UndoLabel);
    }

    [Fact]
    public void Applying_clears_the_history()
    {
        var plan = Plans.Sample();
        plan.Checkpoint("rename");
        plan.Rename(plan.Rows[0], "Ground");
        plan.ClearHistory();
        Assert.Null(plan.UndoLabel);
        Assert.Null(plan.RedoLabel);
    }

    [Fact]
    public void Undo_survives_a_round_trip_through_display()
    {
        var plan = Plans.Sample();
        plan.Checkpoint("add");
        plan.Generate(2);
        plan.RefreshDisplay();
        plan.Undo();
        plan.RefreshDisplay();
        Assert.Equal(["Level 1", "Level 2"], Plans.Names(plan));
        Assert.Equal(0, plan.Summary().Changes);
    }
}
