namespace AnonGee.Core.Levels;

/// <summary>What Apply will do to a level.</summary>
public enum LevelState
{
    /// <summary>In the model, unchanged.</summary>
    Existing,

    /// <summary>Not in the model yet: Apply creates it.</summary>
    New,

    /// <summary>In the model, renamed.</summary>
    Rename,

    /// <summary>In the model, moved.</summary>
    Move,

    /// <summary>In the model, renamed and moved.</summary>
    Edit,

    /// <summary>In the model, staged for deletion.</summary>
    Delete,
}

/// <summary>How sure the detector was about a row, bucketed for display.</summary>
public enum ConfidenceBand
{
    /// <summary>Not detected (from the model or generated).</summary>
    None,

    /// <summary>Under 45 %: check before applying.</summary>
    Low,

    /// <summary>45 % to 74 %.</summary>
    Mid,

    /// <summary>75 % and over.</summary>
    High,
}

/// <summary>A level as read from the model, the input to <see cref="LevelPlan.LoadExisting"/>.</summary>
/// <param name="Id">Element id.</param>
/// <param name="Name">Level name.</param>
/// <param name="ElevationMm">Elevation in millimetres.</param>
/// <param name="ProjectText">The elevation formatted in the project's own units.</param>
/// <param name="Plans">Names of the plan views on this level.</param>
/// <param name="Elements">How many model elements are hosted on it.</param>
public sealed record ExistingLevel(long Id, string Name, double ElevationMm, string ProjectText = "", IReadOnlyList<string>? Plans = null, int Elements = 0);

/// <summary>
/// One row of the level table: a level in the model or a proposed one, its pending change, and
/// the text the table shows. Compared by reference: the plan keeps the same object for a level
/// until undo or a reload replaces it.
/// </summary>
public sealed class LevelRow
{
    /// <summary>Creates a row. With an <paramref name="id"/> it is an existing level, else a new one.</summary>
    public LevelRow(string name, double elevationMm, long? id = null, string source = "Model")
    {
        Name = name ?? string.Empty;
        ElevationMm = elevationMm;
        Id = id;
        OriginalName = id is null ? null : Name;
        OriginalElevationMm = id is null ? null : elevationMm;
        State = id is null ? LevelState.New : LevelState.Existing;
        Source = source ?? string.Empty;
        SourceText = Source;
    }

    /// <summary>Current (possibly edited) name.</summary>
    public string Name { get; set; }

    /// <summary>Current (possibly edited) elevation in millimetres.</summary>
    public double ElevationMm { get; set; }

    /// <summary>Element id, or null for a level that is not in the model yet.</summary>
    public long? Id { get; }

    /// <summary>The name in the model, or null for a new level.</summary>
    public string? OriginalName { get; internal set; }

    /// <summary>The elevation in the model, or null for a new level.</summary>
    public double? OriginalElevationMm { get; internal set; }

    /// <summary>What Apply will do.</summary>
    public LevelState State { get; set; }

    /// <summary>Detector confidence, or null when the row was not detected.</summary>
    public int? Confidence { get; set; }

    /// <summary>Why the detector was as sure as it was.</summary>
    public IReadOnlyList<string> Reasons { get; set; } = [];

    /// <summary>The text the row was detected from.</summary>
    public string Raw { get; set; } = string.Empty;

    /// <summary>Plan views on this level.</summary>
    public IReadOnlyList<string> Plans { get; set; } = [];

    /// <summary>Elements hosted on this level.</summary>
    public int Elements { get; set; }

    /// <summary>Where the row came from: Model, Generated, Text note, DXF, Pasted, ...</summary>
    public string Source { get; set; }

    /// <summary>True for a level not in the model yet.</summary>
    public bool IsNew => Id is null;

    /// <summary>Renamed against the model (and not being deleted).</summary>
    public bool Renamed => !IsNew && State != LevelState.Delete && OriginalName is not null && Name != OriginalName;

    /// <summary>Moved more than half a millimetre against the model (and not being deleted).</summary>
    public bool Moved => !IsNew && State != LevelState.Delete && OriginalElevationMm is { } original && Math.Abs(ElevationMm - original) > 0.5;

    // ── display text, filled by LevelPlan.RefreshDisplay ─────────────

    /// <summary>Elevation in millimetres ("3500").</summary>
    public string ElevationText { get; internal set; } = string.Empty;

    /// <summary>Elevation in the project's units.</summary>
    public string ProjectText { get; set; } = string.Empty;

    /// <summary>Storey height under this row ("+3000", "base" for the lowest).</summary>
    public string DeltaText { get; internal set; } = string.Empty;

    /// <summary>"In model", "New", "Rename", ...</summary>
    public string StateText { get; internal set; } = string.Empty;

    /// <summary>Same as <see cref="Source"/>.</summary>
    public string SourceText { get; internal set; }

    /// <summary>"85%" or "—".</summary>
    public string ConfidenceText { get; internal set; } = string.Empty;

    /// <summary>Confidence bucket, for the table's colour.</summary>
    public ConfidenceBand ConfidenceBand { get; internal set; }

    /// <summary>Plan view count, or "—".</summary>
    public string ViewsText { get; internal set; } = string.Empty;

    /// <summary>Hosted element count, or "—".</summary>
    public string CountText { get; internal set; } = string.Empty;

    /// <summary>The first issue on the row, else the detector's reasons, else what changed.</summary>
    public string NoteText { get; internal set; } = string.Empty;

    /// <summary>Recomputes <see cref="State"/> from the edits (a row staged for deletion stays so).</summary>
    public void RefreshState()
    {
        if (State == LevelState.Delete)
        {
            return;
        }

        if (IsNew)
        {
            State = LevelState.New;
            return;
        }

        State = (Renamed, Moved) switch
        {
            (true, true) => LevelState.Edit,
            (true, false) => LevelState.Rename,
            (false, true) => LevelState.Move,
            _ => LevelState.Existing,
        };
    }

    /// <inheritdoc />
    public override string ToString() =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Name} {ElevationMm:F0}mm {State}");
}

/// <summary>One problem the plan found.</summary>
/// <param name="IsError">True blocks Apply; false is a warning worth reading.</param>
/// <param name="Row">The row it is about.</param>
/// <param name="Message">What is wrong.</param>
public sealed record PlanIssue(bool IsError, LevelRow Row, string Message);

/// <summary>Counts of rows by pending change.</summary>
public sealed record PlanSummary(int Total, int New, int Rename, int Move, int Edit, int Delete, int Existing)
{
    /// <summary>How many rows Apply would change.</summary>
    public int Changes => New + Rename + Move + Edit + Delete;
}

/// <summary>A level Apply creates.</summary>
public sealed record LevelCreate(string Name, double ElevationMm);

/// <summary>A level Apply renames.</summary>
public sealed record LevelRename(long Id, string Name, string Was);

/// <summary>A level Apply moves.</summary>
public sealed record LevelMove(long Id, double ElevationMm, double WasMm, string Name);

/// <summary>A level Apply deletes.</summary>
public sealed record LevelDelete(long Id, string Name);

/// <summary>
/// The whole change set as plain data, handed to the Revit side.
/// </summary>
/// <param name="Creates">Levels to create.</param>
/// <param name="Renames">Levels to rename.</param>
/// <param name="Moves">Levels to move.</param>
/// <param name="Deletes">Levels to delete.</param>
/// <param name="CreateViews">Give each new level plan views.</param>
/// <param name="ViewTypeIds">View family types to create, when <paramref name="CreateViews"/> is on.</param>
/// <param name="ViewTemplateId">Template for the new views, or null.</param>
public sealed record LevelChangeSet(
    IReadOnlyList<LevelCreate> Creates,
    IReadOnlyList<LevelRename> Renames,
    IReadOnlyList<LevelMove> Moves,
    IReadOnlyList<LevelDelete> Deletes,
    bool CreateViews,
    IReadOnlyList<long> ViewTypeIds,
    long? ViewTemplateId)
{
    /// <summary>True when there is nothing to write.</summary>
    public bool IsEmpty => Creates.Count == 0 && Renames.Count == 0 && Moves.Count == 0 && Deletes.Count == 0;
}
