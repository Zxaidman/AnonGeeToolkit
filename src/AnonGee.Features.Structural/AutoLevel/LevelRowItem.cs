using AnonGee.Core.Levels;
using AnonGee.UI.Status;

namespace AnonGee.Features.Structural.AutoLevel;

/// <summary>Which table column an inline edit came from.</summary>
public enum LevelColumn
{
    /// <summary>Level name.</summary>
    Name,

    /// <summary>Elevation (mm, or any unit typed).</summary>
    Elevation,

    /// <summary>Δ below: the storey height under the row.</summary>
    Gap,
}

/// <summary>
/// One row of the level table as the window shows it. A snapshot of a <see cref="LevelRow"/>'s
/// display text, rebuilt on every refresh; edits go through <see cref="AutoLevelViewModel.CommitEdit"/>,
/// never through bindings, so the plan's rules (unique names, any typed unit, history) always apply.
/// </summary>
public sealed class LevelRowItem
{
    /// <summary>Wraps <paramref name="row"/>; its display text must be fresh (<see cref="LevelPlan.RefreshDisplay"/>).</summary>
    public LevelRowItem(LevelRow row, bool isChecked)
    {
        Row = row ?? throw new ArgumentNullException(nameof(row));
        IsChecked = isChecked;
        Name = row.Name;
        ElevationText = row.ElevationText;
        ProjectText = row.ProjectText;
        DeltaText = row.DeltaText;
        StateText = row.StateText;
        SourceText = row.SourceText;
        ViewsText = row.ViewsText;
        CountText = row.CountText;
        NoteText = row.NoteText;
        Confidence = row.ConfidenceBand switch
        {
            ConfidenceBand.High => StatusMessage.Success(row.ConfidenceText),
            ConfidenceBand.Mid => StatusMessage.Info(row.ConfidenceText),
            ConfidenceBand.Low => StatusMessage.Error(row.ConfidenceText),
            _ => null,
        };
        Tooltip = row.Reasons.Count > 0 ? $"{row.Raw}\n{string.Join(", ", row.Reasons)}" : row.NoteText;
    }

    /// <summary>The plan row (live: the stack drawing reads its elevation during a drag).</summary>
    public LevelRow Row { get; }

    /// <summary>Ticked in the table.</summary>
    public bool IsChecked { get; set; }

    /// <summary>Level name.</summary>
    public string Name { get; }

    /// <summary>Elevation in millimetres.</summary>
    public string ElevationText { get; }

    /// <summary>Elevation in project units.</summary>
    public string ProjectText { get; }

    /// <summary>Storey height under the row.</summary>
    public string DeltaText { get; }

    /// <summary>What Apply will do.</summary>
    public string StateText { get; }

    /// <summary>Where the row came from.</summary>
    public string SourceText { get; }

    /// <summary>Detector confidence as a badge; null when the row was not detected.</summary>
    public StatusMessage? Confidence { get; }

    /// <summary>Plan view count.</summary>
    public string ViewsText { get; }

    /// <summary>Hosted element count.</summary>
    public string CountText { get; }

    /// <summary>First issue, detector reasons, or what changed.</summary>
    public string NoteText { get; }

    /// <summary>The detected text and reasons, for the row tooltip.</summary>
    public string Tooltip { get; }

    /// <summary>True when the row is staged for deletion.</summary>
    public bool IsDeleted => Row.State == LevelState.Delete;
}
