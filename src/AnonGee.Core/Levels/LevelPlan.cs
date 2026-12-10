using System.Globalization;

namespace AnonGee.Core.Levels;

/// <summary>A batch-rename rule: either affixes + find/replace + case, or a renumbering template.</summary>
/// <param name="Prefix">Put in front of each name.</param>
/// <param name="Suffix">Put after each name.</param>
/// <param name="Find">Text to look for (exact case).</param>
/// <param name="Replace">What to put in its place.</param>
/// <param name="Case">Case for the whole name.</param>
/// <param name="UseTemplate">Renumber from <paramref name="Template"/> instead.</param>
/// <param name="Template">Naming template (see <see cref="LevelNaming.RenderTemplate"/>).</param>
/// <param name="StartIndex">Index of the lowest renamed level.</param>
public sealed record RenameRule(
    string Prefix = "",
    string Suffix = "",
    string Find = "",
    string Replace = "",
    NameCase Case = NameCase.Keep,
    bool UseTemplate = false,
    string Template = "",
    int StartIndex = 1)
{
    /// <summary>The name <paramref name="row"/> would get as the <paramref name="offset"/>-th target.</summary>
    public string Propose(LevelRow row, int offset)
    {
        ArgumentNullException.ThrowIfNull(row);
        return UseTemplate && !string.IsNullOrEmpty(Template)
            ? LevelNaming.RenderTemplate(Template, StartIndex + offset, row.ElevationMm, row.Name)
            : LevelNaming.ApplyAffixes(row.Name, Prefix, Suffix, Find, Replace, Case);
    }
}

/// <summary>
/// The level plan: what the model has, what the user wants, and what Apply changes.
/// </summary>
/// <remarks>
/// Ported from AutoLevel's <c>planner.py</c>. One row per level (existing or proposed); edits are
/// tracked against the model's own values, validated, and finally handed to the Revit side as a
/// plain <see cref="LevelChangeSet"/>. No Revit types, so the whole thing is tested anywhere.
/// The plan also keeps its own undo history: everything here happens before anything is
/// written, so the user can drag a level, think better of it, and step back without the model
/// ever hearing about it. Revit's own undo still covers the single transaction Apply commits.
/// </remarks>
public sealed class LevelPlan
{
    /// <summary>
    /// Two levels closer than this are almost certainly a mistake: a duplicated annotation, or
    /// millimetres typed where metres were meant.
    /// </summary>
    public const double MinSeparationMm = 100.0;

    /// <summary>How close a detected level must be to an existing one to be the same level.</summary>
    public const double DefaultMatchToleranceMm = 25.0;

    /// <summary>Storey height when none is given.</summary>
    public const double DefaultStoreyMm = 3000.0;

    /// <summary>
    /// How many staged edits can be walked back. Each step is a copy of the row values, so this
    /// costs a few kilobytes for a stack of any realistic size.
    /// </summary>
    public const int HistoryDepth = 60;

    private static readonly Dictionary<LevelState, string> StateLabels = new()
    {
        [LevelState.Existing] = "In model",
        [LevelState.New] = "New",
        [LevelState.Rename] = "Rename",
        [LevelState.Move] = "Move",
        [LevelState.Edit] = "Rename + move",
        [LevelState.Delete] = "Delete",
    };

    private readonly List<(string Label, RowState[] Snapshot)> _undo = [];
    private readonly List<(string Label, RowState[] Snapshot)> _redo = [];
    private List<LevelRow> _rows = [];
    private List<PlanIssue> _issues = [];

    /// <summary>Creates an empty plan.</summary>
    /// <param name="unitHint">Unit a bare typed number means (normally mm).</param>
    public LevelPlan(string unitHint = "mm") => UnitHint = unitHint;

    /// <summary>Every row, lowest first (rows staged for deletion included).</summary>
    public IReadOnlyList<LevelRow> Rows => _rows;

    /// <summary>Unit a bare typed number means.</summary>
    public string UnitHint { get; }

    /// <summary>Problems found by the last <see cref="Validate"/>.</summary>
    public IReadOnlyList<PlanIssue> Issues => _issues;

    /// <summary>How many steps <see cref="Undo"/> can take.</summary>
    public int UndoDepth => _undo.Count;

    /// <summary>Label of the step <see cref="Undo"/> would undo, or null.</summary>
    public string? UndoLabel => _undo.Count > 0 ? _undo[^1].Label : null;

    /// <summary>Label of the step <see cref="Redo"/> would redo, or null.</summary>
    public string? RedoLabel => _redo.Count > 0 ? _redo[^1].Label : null;

    /// <summary>True when Apply would be refused.</summary>
    public bool HasBlockingIssues => _issues.Any(i => i.IsError);

    // ── undo / redo over the staged plan ─────────────────────────────

    /// <summary>Remembers the plan as it is, so <paramref name="label"/> can be undone. Clears redo.</summary>
    public void Checkpoint(string label)
    {
        _undo.Add((label, Snapshot()));
        if (_undo.Count > HistoryDepth)
        {
            _undo.RemoveAt(0);
        }

        _redo.Clear();
    }

    /// <summary>Forgets the last checkpoint, for an action that changed nothing.</summary>
    public void DropCheckpoint()
    {
        if (_undo.Count > 0)
        {
            _undo.RemoveAt(_undo.Count - 1);
        }
    }

    /// <summary>
    /// Drops the last checkpoint when the action it guarded changed nothing.
    /// </summary>
    /// <remarks>
    /// Typing a cell's own value straight back is a common thing to do (the Δ column shows
    /// "+3000" and you press Enter), and it should not leave an undo step that undoes nothing.
    /// </remarks>
    /// <returns>True when the checkpoint was dropped.</returns>
    public bool DropCheckpointIfUnchanged()
    {
        if (_undo.Count > 0 && _undo[^1].Snapshot.SequenceEqual(Snapshot()))
        {
            _undo.RemoveAt(_undo.Count - 1);
            return true;
        }

        return false;
    }

    /// <summary>Steps back one checkpoint.</summary>
    /// <returns>The label undone, or null when there was nothing to undo.</returns>
    public string? Undo() => Step(_undo, _redo);

    /// <summary>Steps forward again.</summary>
    /// <returns>The label redone, or null when there was nothing to redo.</returns>
    public string? Redo() => Step(_redo, _undo);

    /// <summary>After Apply the model has moved on; the old steps mean nothing.</summary>
    public void ClearHistory()
    {
        _undo.Clear();
        _redo.Clear();
    }

    // ── loading ──────────────────────────────────────────────────────

    /// <summary>Seeds the plan from the model. Drops every pending change (not the history).</summary>
    public LevelPlan LoadExisting(IEnumerable<ExistingLevel>? levels)
    {
        _rows = [];
        foreach (var level in levels ?? [])
        {
            _rows.Add(new LevelRow(level.Name, level.ElevationMm, level.Id)
            {
                Plans = [.. level.Plans ?? []],
                Elements = level.Elements,
                ProjectText = level.ProjectText,
            });
        }

        Resort();
        return this;
    }

    // ── adding ───────────────────────────────────────────────────────

    /// <summary>
    /// Folds detected candidates into the plan.
    /// </summary>
    /// <remarks>
    /// A candidate that lands on an existing level (within <paramref name="toleranceMm"/>) is not
    /// a new level: it is that level, possibly better named. Only the unmatched ones are created.
    /// Names from drawings are sanitized on the way in.
    /// </remarks>
    /// <returns>How many rows were created, matched, and renamed from the drawing.</returns>
    public (int Created, int Matched, int Renamed) AddCandidates(IEnumerable<ElevationCandidate>? candidates,
        double toleranceMm = DefaultMatchToleranceMm, bool adoptNames = true, string source = "Detected")
    {
        int created = 0, matched = 0, renamed = 0;
        foreach (var candidate in candidates ?? [])
        {
            var existing = Nearest(candidate.ElevationMm, toleranceMm, skipNew: false);
            if (existing is not null)
            {
                matched++;
                existing.Confidence = candidate.Confidence;
                existing.Reasons = [.. candidate.Reasons];
                existing.Raw = candidate.Raw;
                var detected = LevelNaming.SanitizeName(candidate.Name);
                if (adoptNames && detected.Length > 0 && detected != existing.Name)
                {
                    existing.Name = LevelNaming.UniqueName(detected, NamesExcept(existing));
                    renamed++;
                }

                existing.RefreshState();
                continue;
            }

            var row = new LevelRow(LevelNaming.SanitizeName(candidate.Name), candidate.ElevationMm,
                source: string.IsNullOrEmpty(candidate.Source) ? source : candidate.Source)
            {
                Confidence = candidate.Confidence,
                Reasons = [.. candidate.Reasons],
                Raw = candidate.Raw,
            };
            if (row.Name.Length == 0)
            {
                row.Name = ElevationText.FormatMetres(candidate.ElevationMm);
            }

            row.Name = LevelNaming.UniqueName(row.Name, NamesExcept(row));
            _rows.Add(row);
            created++;
        }

        Resort();
        return (created, matched, renamed);
    }

    /// <summary>
    /// The names <see cref="Generate"/> would give, without changing the plan (the preview uses this).
    /// </summary>
    /// <param name="count">How many names.</param>
    /// <param name="baseMm">Elevation the first new level stacks on.</param>
    /// <param name="heightMm">Storey height.</param>
    /// <param name="followModel">
    /// Continue the model's own naming; falls back to <paramref name="template"/> when the existing
    /// names have no pattern to continue.
    /// </param>
    /// <param name="template">Naming template.</param>
    /// <param name="startIndex">First index, or null to carry on from the highest in use.</param>
    /// <param name="label">Value for <c>{label}</c>.</param>
    /// <returns>The names and a note saying where they came from.</returns>
    public (IReadOnlyList<string> Names, string Note) ProposeNames(int count, double baseMm, double heightMm,
        bool followModel, string template, int? startIndex = null, string label = "")
    {
        count = Math.Max(0, count);
        var live = LiveRows();
        var note = string.Empty;
        if (followModel)
        {
            var convention = LevelNaming.LearnConvention(live.Select(r => r.Name));
            if (convention is not null)
            {
                return (convention.NextNames(count, startIndex), convention.Describe());
            }

            note = "no naming pattern in the model — used the template";
        }

        var first = startIndex ?? NextTemplateIndex();
        var names = Enumerable.Range(0, count)
            .Select(i => LevelNaming.RenderTemplate(template, first + i, baseMm + (heightMm * (i + 1)), label))
            .ToList();
        return (names, note.Length > 0 ? note : "named from the template");
    }

    /// <summary>
    /// Adds <paramref name="count"/> levels, <paramref name="heightMm"/> apart, above <paramref name="baseMm"/>
    /// (the top of the stack when null). See <see cref="ProposeNames"/> for the naming.
    /// </summary>
    /// <returns>How many were added and where the names came from.</returns>
    public (int Added, string Note) Generate(int count, double heightMm = DefaultStoreyMm, double? baseMm = null,
        bool followModel = true, string template = "Level {n}", int? startIndex = null, string label = "", string source = "Generated")
    {
        count = Math.Max(0, count);
        if (count == 0)
        {
            return (0, "nothing to add");
        }

        var height = heightMm == 0 ? DefaultStoreyMm : heightMm;
        var live = LiveRows();
        var start = baseMm ?? (live.Count > 0 ? live[^1].ElevationMm : 0.0);
        var (names, note) = ProposeNames(count, start, height, followModel, template, startIndex, label);
        for (var i = 0; i < count; i++)
        {
            var name = LevelNaming.UniqueName(LevelNaming.SanitizeName(names[i]), NamesExcept(null));
            _rows.Add(new LevelRow(name, start + (height * (i + 1)), source: source));
        }

        Resort();
        return (count, note);
    }

    // ── editing ──────────────────────────────────────────────────────

    /// <summary>Renames one row. Refuses empty, prohibited and duplicate names.</summary>
    public (bool Ok, string Message) Rename(LevelRow row, string? name)
    {
        ArgumentNullException.ThrowIfNull(row);
        var cleaned = (name ?? string.Empty).Trim();
        var (ok, message) = LevelNaming.IsValidName(cleaned);
        if (!ok)
        {
            return (false, message);
        }

        if (FindName(cleaned, row) is not null)
        {
            return (false, $"\"{cleaned}\" is already taken.");
        }

        row.Name = cleaned;
        row.RefreshState();
        return (true, string.Empty);
    }

    /// <summary>Moves one level to a typed elevation ("3500", "3.5 m", "+3.500", "11'-6\"").</summary>
    public (bool Ok, string Message) SetElevation(LevelRow row, string? text, bool pushAbove = false)
    {
        var value = ElevationText.ParseElevationInput(text, UnitHint);
        return value is { } mm ? SetElevation(row, mm, pushAbove) : (false, "Couldn't read that elevation.");
    }

    /// <summary>Moves one level. With <paramref name="pushAbove"/>, everything higher moves with it.</summary>
    public (bool Ok, string Message) SetElevation(LevelRow row, double elevationMm, bool pushAbove = false)
    {
        ArgumentNullException.ThrowIfNull(row);
        var delta = elevationMm - row.ElevationMm;
        if (pushAbove && Math.Abs(delta) > 0.5)
        {
            foreach (var other in LiveRows())
            {
                if (!ReferenceEquals(other, row) && other.ElevationMm > row.ElevationMm)
                {
                    other.ElevationMm += delta;
                    other.RefreshState();
                }
            }
        }

        row.ElevationMm = elevationMm;
        row.RefreshState();
        Resort();
        return (true, string.Empty);
    }

    /// <summary>Sets the storey height under a row from typed text (the Δ column).</summary>
    public (bool Ok, string Message) SetGapBelow(LevelRow row, string? text)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (LiveIndexOf(row) <= 0)
        {
            return SetGapBelow(row, 0.0); // Not in the stack, or the lowest: that says why.
        }

        var gap = ElevationText.ParseElevationInput(text, UnitHint);
        return gap is { } mm ? SetGapBelow(row, mm) : (false, "Couldn't read that as a gap.");
    }

    /// <summary>
    /// Sets the storey height under <paramref name="row"/>: the row moves, and everything above moves with it.
    /// </summary>
    /// <remarks>
    /// Editing a gap is not the same as editing an elevation. You are saying "this storey is 4 m
    /// tall", which leaves every storey above it exactly as tall as it was. A level at 7000 with
    /// 3000 above it, given a gap of 4000, goes to 8000 and takes the 10000 up to 11000.
    /// </remarks>
    public (bool Ok, string Message) SetGapBelow(LevelRow row, double gapMm)
    {
        ArgumentNullException.ThrowIfNull(row);
        var live = LiveRows();
        var index = LiveIndexOf(row);
        if (index < 0)
        {
            return (false, "That level isn't in the stack.");
        }

        if (index == 0)
        {
            return (false, $"\"{row.Name}\" is the lowest level — there is nothing below it to measure from.");
        }

        var target = live[index - 1].ElevationMm + gapMm;
        var delta = target - row.ElevationMm;
        if (Math.Abs(delta) < 0.5)
        {
            return (true, string.Empty);
        }

        foreach (var other in live.Skip(index))
        {
            other.ElevationMm += delta;
            other.RefreshState();
        }

        Resort();
        return (true, string.Empty);
    }

    /// <summary>
    /// Spaces <paramref name="rows"/> evenly, leaving the lowest of them where it is.
    /// </summary>
    /// <remarks>
    /// With no rows this is the whole stack. The window always passes the ticked ones: a button
    /// that silently moved every level in the model because nothing was selected is not a button
    /// anyone wants twice. Levels not passed in do not move; the order given is ignored.
    /// </remarks>
    /// <returns>How many rows moved.</returns>
    public int Respace(double heightMm, IEnumerable<LevelRow>? rows = null)
    {
        var ordered = LiveRows();
        if (rows is not null)
        {
            var wanted = rows.ToHashSet(ReferenceEqualityComparer.Instance);
            ordered = ordered.Where(wanted.Contains).ToList();
        }

        if (ordered.Count < 2)
        {
            return 0;
        }

        var height = heightMm == 0 ? DefaultStoreyMm : heightMm;
        var anchor = ordered[0];
        var changed = 0;
        for (var step = 1; step < ordered.Count; step++)
        {
            var row = ordered[step];
            var target = anchor.ElevationMm + (height * step);
            if (Math.Abs(row.ElevationMm - target) > 0.5)
            {
                row.ElevationMm = target;
                row.RefreshState();
                changed++;
            }
        }

        Resort();
        return changed;
    }

    /// <summary>
    /// Renames several rows by <paramref name="rule"/>. A name that would clash or that Revit
    /// refuses is skipped and reported, never forced.
    /// </summary>
    /// <returns>How many were renamed, and the proposed names that were skipped.</returns>
    public (int Changed, IReadOnlyList<string> Collisions) BatchRename(IEnumerable<LevelRow>? rows, RenameRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        var targets = (rows ?? []).Where(r => r.State != LevelState.Delete).ToList();
        var changed = 0;
        var collisions = new List<string>();
        for (var offset = 0; offset < targets.Count; offset++)
        {
            var row = targets[offset];
            var proposed = rule.Propose(row, offset);
            if (proposed.Length == 0 || proposed == row.Name)
            {
                continue;
            }

            if (LevelNaming.BadCharacters(proposed).Count > 0 || FindName(proposed, row) is not null)
            {
                collisions.Add(proposed);
                continue;
            }

            row.Name = proposed;
            row.RefreshState();
            changed++;
        }

        return (changed, collisions);
    }

    /// <summary>
    /// Stages rows for deletion (a new row is simply dropped), or with <paramref name="deleted"/>
    /// false, takes the deletion back.
    /// </summary>
    /// <returns>How many rows changed.</returns>
    public int MarkDelete(IEnumerable<LevelRow>? rows, bool deleted = true)
    {
        var count = 0;
        foreach (var row in (rows ?? []).ToList())
        {
            if (row.IsNew)
            {
                if (deleted && _rows.Remove(row))
                {
                    count++;
                }

                continue;
            }

            row.State = deleted ? LevelState.Delete : LevelState.Existing;
            if (!deleted)
            {
                row.RefreshState();
            }

            count++;
        }

        Resort();
        return count;
    }

    /// <summary>Drops everything not yet in the model and undoes every pending edit.</summary>
    public void RemoveProposed()
    {
        _rows = _rows.Where(r => !r.IsNew).ToList();
        foreach (var row in _rows)
        {
            row.Name = row.OriginalName ?? row.Name;
            row.ElevationMm = row.OriginalElevationMm ?? row.ElevationMm;
            row.Confidence = null;
            row.Reasons = [];
            row.State = LevelState.Existing;
        }

        Resort();
    }

    // ── queries ──────────────────────────────────────────────────────

    /// <summary>Rows not staged for deletion, lowest first.</summary>
    public List<LevelRow> LiveRows() => _rows.Where(r => r.State != LevelState.Delete).ToList();

    /// <summary>The live row nearest <paramref name="elevationMm"/> within the tolerance, or null.</summary>
    public LevelRow? Nearest(double elevationMm, double toleranceMm, bool skipNew = true)
    {
        LevelRow? best = null;
        var bestGap = double.MaxValue;
        foreach (var row in _rows)
        {
            if (row.State == LevelState.Delete || (skipNew && row.IsNew))
            {
                continue;
            }

            var gap = Math.Abs(row.ElevationMm - elevationMm);
            if (gap <= toleranceMm && gap < bestGap)
            {
                best = row;
                bestGap = gap;
            }
        }

        return best;
    }

    /// <summary>The live row directly below <paramref name="row"/>, or null for the lowest.</summary>
    public LevelRow? RowBelow(LevelRow row)
    {
        var index = LiveIndexOf(row);
        return index > 0 ? LiveRows()[index - 1] : null;
    }

    // ── validation and display ───────────────────────────────────────

    /// <summary>Everything that would fail at Apply (errors), or should give the user pause (warnings).</summary>
    public IReadOnlyList<PlanIssue> Validate()
    {
        var issues = new List<PlanIssue>();
        var live = LiveRows();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in live)
        {
            var key = row.Name.Trim().ToLowerInvariant();
            if (key.Length == 0)
            {
                issues.Add(new PlanIssue(true, row, "This level has no name."));
                continue;
            }

            var bad = LevelNaming.BadCharacters(row.Name);
            if (bad.Count > 0)
            {
                issues.Add(new PlanIssue(true, row, LevelNaming.DescribeBad(bad)));
            }

            if (!seen.Add(key))
            {
                issues.Add(new PlanIssue(true, row, "Duplicate name — Revit needs unique level names."));
            }
        }

        for (var i = 0; i < live.Count - 1; i++)
        {
            var gap = live[i + 1].ElevationMm - live[i].ElevationMm;
            if (Math.Abs(gap) < MinSeparationMm)
            {
                issues.Add(new PlanIssue(false, live[i + 1],
                    string.Create(CultureInfo.InvariantCulture, $"Only {gap:F0} mm above \"{live[i].Name}\".")));
            }
        }

        foreach (var row in _rows.Where(r => r.State == LevelState.Delete && r.Elements > 0))
        {
            issues.Add(new PlanIssue(false, row,
                string.Create(CultureInfo.InvariantCulture, $"{row.Elements} element(s) are hosted on this level.")));
        }

        _issues = issues;
        return issues;
    }

    /// <summary>
    /// Re-sorts, validates and recomputes every string the table shows. Call after any change.
    /// </summary>
    /// <param name="formatter">Millimetres to project-unit text; null shows <c>+3.500</c> metres.</param>
    public IReadOnlyList<LevelRow> RefreshDisplay(Func<double, string>? formatter = null)
    {
        Resort();
        Validate();
        var noted = new Dictionary<LevelRow, string>(ReferenceEqualityComparer.Instance);
        foreach (var issue in _issues)
        {
            noted.TryAdd(issue.Row, issue.Message);
        }

        var invariant = CultureInfo.InvariantCulture;
        LevelRow? previous = null;
        foreach (var row in _rows)
        {
            row.RefreshState();
            row.ElevationText = ElevationText.FormatMm(row.ElevationMm);
            row.ProjectText = formatter is not null ? formatter(row.ElevationMm) : ElevationText.FormatMetres(row.ElevationMm);
            row.StateText = StateLabels[row.State];
            row.SourceText = row.Source;
            row.ConfidenceText = row.Confidence is { } confidence ? confidence.ToString(invariant) + "%" : "—";
            row.ConfidenceBand = Band(row.Confidence);
            row.CountText = row.Elements > 0 ? row.Elements.ToString(invariant) : "—";
            row.ViewsText = row.Plans.Count > 0 ? row.Plans.Count.ToString(invariant) : "—";
            if (row.State == LevelState.Delete)
            {
                row.DeltaText = "—";
            }
            else if (previous is null)
            {
                row.DeltaText = "base";
            }
            else
            {
                // Always written with a "+" so the cell reads as a storey height; a negative gap
                // shows as "+-50", which the elevation parser still reads back as -50.
                row.DeltaText = "+" + (row.ElevationMm - previous.ElevationMm).ToString("F0", invariant);
            }

            if (row.State != LevelState.Delete)
            {
                previous = row;
            }

            row.NoteText = noted.TryGetValue(row, out var message)
                ? message
                : row.Reasons.Count > 0
                    ? string.Join(", ", row.Reasons.Take(2))
                    : row.State switch
                    {
                        LevelState.Rename => $"was \"{row.OriginalName}\"",
                        LevelState.Move => string.Create(invariant, $"was {row.OriginalElevationMm:F0} mm"),
                        LevelState.Edit => string.Create(invariant, $"was \"{row.OriginalName}\" at {row.OriginalElevationMm:F0} mm"),
                        _ => string.Empty,
                    };
        }

        return _rows;
    }

    /// <summary>Counts rows by pending change.</summary>
    public PlanSummary Summary()
    {
        int Count(LevelState state) => _rows.Count(r => r.State == state);
        return new PlanSummary(_rows.Count, Count(LevelState.New), Count(LevelState.Rename), Count(LevelState.Move),
            Count(LevelState.Edit), Count(LevelState.Delete), Count(LevelState.Existing));
    }

    /// <summary>The change set as plain data for the Revit side.</summary>
    public LevelChangeSet ToChangeSet(bool createViews = false, IEnumerable<long>? viewTypeIds = null, long? viewTemplateId = null)
    {
        var creates = new List<LevelCreate>();
        var renames = new List<LevelRename>();
        var moves = new List<LevelMove>();
        var deletes = new List<LevelDelete>();
        foreach (var row in _rows)
        {
            if (row.State == LevelState.Delete)
            {
                if (row.Id is { } deleteId)
                {
                    deletes.Add(new LevelDelete(deleteId, row.Name));
                }

                continue;
            }

            if (row.Id is not { } id)
            {
                creates.Add(new LevelCreate(row.Name, row.ElevationMm));
                continue;
            }

            if (row.Renamed)
            {
                renames.Add(new LevelRename(id, row.Name, row.OriginalName ?? string.Empty));
            }

            if (row.Moved)
            {
                moves.Add(new LevelMove(id, row.ElevationMm, row.OriginalElevationMm ?? row.ElevationMm, row.Name));
            }
        }

        return new LevelChangeSet(creates, renames, moves, deletes, createViews, [.. viewTypeIds ?? []], viewTemplateId);
    }

    // ── internals ────────────────────────────────────────────────────

    private static ConfidenceBand Band(int? confidence) => confidence switch
    {
        null => ConfidenceBand.None,
        >= 75 => ConfidenceBand.High,
        >= 45 => ConfidenceBand.Mid,
        _ => ConfidenceBand.Low,
    };

    private void Resort() =>
        _rows = _rows.OrderBy(r => r.ElevationMm).ThenBy(r => r.Name, StringComparer.Ordinal).ToList();

    private int LiveIndexOf(LevelRow row) => LiveRows().FindIndex(r => ReferenceEquals(r, row));

    private List<string> NamesExcept(LevelRow? row) =>
        _rows.Where(r => !ReferenceEquals(r, row) && r.State != LevelState.Delete).Select(r => r.Name).ToList();

    private LevelRow? FindName(string name, LevelRow? skip)
    {
        var wanted = name.Trim();
        return _rows.FirstOrDefault(r => !ReferenceEquals(r, skip) && r.State != LevelState.Delete
            && string.Equals(r.Name.Trim(), wanted, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Starts numbering after the highest all-digit word already in use, else at 1.</summary>
    private int NextTemplateIndex()
    {
        int? highest = null;
        foreach (var row in LiveRows())
        {
            foreach (var token in LevelNaming.SplitWords(row.Name))
            {
                var (_, body, _) = LevelNaming.SplitAffixes(token);
                if (body.Length > 0 && body.All(c => c is >= '0' and <= '9')
                    && int.TryParse(body, NumberStyles.None, CultureInfo.InvariantCulture, out var value))
                {
                    highest = highest is null ? value : Math.Max(highest.Value, value);
                }
            }
        }

        return highest is null ? 1 : highest.Value + 1;
    }

    private string? Step(List<(string Label, RowState[] Snapshot)> from, List<(string Label, RowState[] Snapshot)> to)
    {
        if (from.Count == 0)
        {
            return null;
        }

        var (label, snapshot) = from[^1];
        from.RemoveAt(from.Count - 1);
        to.Add((label, Snapshot()));
        Restore(snapshot);
        return label;
    }

    private RowState[] Snapshot() => _rows.Select(RowState.Of).ToArray();

    private void Restore(RowState[] snapshot) => _rows = snapshot.Select(s => s.ToRow()).ToList();

    /// <summary>Every value of a row, compared by value, so a history step that changed nothing can be recognised.</summary>
    private sealed record RowState(
        string Name, double ElevationMm, long? Id, string? OriginalName, double? OriginalElevationMm, LevelState State,
        int? Confidence, string[] Reasons, string Raw, string[] Plans, int Elements, string Source, string ProjectText)
    {
        public static RowState Of(LevelRow row) => new(
            row.Name, row.ElevationMm, row.Id, row.OriginalName, row.OriginalElevationMm, row.State,
            row.Confidence, [.. row.Reasons], row.Raw, [.. row.Plans], row.Elements, row.Source, row.ProjectText);

        public LevelRow ToRow() => new(Name, ElevationMm, Id, Source)
        {
            OriginalName = OriginalName,
            OriginalElevationMm = OriginalElevationMm,
            State = State,
            Confidence = Confidence,
            Reasons = [.. Reasons],
            Raw = Raw,
            Plans = [.. Plans],
            Elements = Elements,
            ProjectText = ProjectText,
        };

        public bool Equals(RowState? other) =>
            other is not null
            && Name == other.Name && ElevationMm.Equals(other.ElevationMm) && Id == other.Id
            && OriginalName == other.OriginalName && Nullable.Equals(OriginalElevationMm, other.OriginalElevationMm)
            && State == other.State && Confidence == other.Confidence && Reasons.SequenceEqual(other.Reasons)
            && Raw == other.Raw && Plans.SequenceEqual(other.Plans) && Elements == other.Elements
            && Source == other.Source && ProjectText == other.ProjectText;

        public override int GetHashCode() => HashCode.Combine(Name, ElevationMm, Id, State);
    }
}
