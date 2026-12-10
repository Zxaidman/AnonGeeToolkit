namespace AnonGee.Core.Levels;

/// <summary>
/// The Auto Level window's options, remembered between sessions through
/// <see cref="Settings.ISettingsStore"/> under <see cref="Key"/>.
/// </summary>
/// <remarks>
/// Ported from AutoLevel's <c>settings.py</c>. Everything here is a preference (how you like the
/// tool set up), never anything about a particular model. Ids are deliberately not stored: a view
/// family type id means nothing in the next project, so view types and the template are
/// remembered by name and re-matched when the model loads. Number boxes are kept as the text the
/// user typed, exactly as the window shows it.
/// </remarks>
public sealed class AutoLevelSettings
{
    /// <summary>Settings-store key.</summary>
    public const string Key = "AutoLevel";

    /// <summary>Detect source: 0 active view, 1 selection, 2 whole model, 3 drawing file. Linked CAD slots are never restored.</summary>
    public int SourceIndex { get; set; }

    /// <summary>Drawing unit: 0 auto-detect, 1 mm, 2 cm, 3 m, 4 ft.</summary>
    public int UnitIndex { get; set; }

    /// <summary>Datum offset in millimetres, as typed.</summary>
    public string DatumMm { get; set; } = "0";

    /// <summary>Match tolerance in millimetres, as typed.</summary>
    public string ToleranceMm { get; set; } = "25";

    /// <summary>Drawing layers to read, comma separated; empty reads all.</summary>
    public string Layers { get; set; } = string.Empty;

    /// <summary>A bare number needs a level word or a sign.</summary>
    public bool RequireEvidence { get; set; } = true;

    /// <summary>Cross-check text positions.</summary>
    public bool CrossCheckPositions { get; set; } = true;

    /// <summary>Rename matching levels to the drawing's name.</summary>
    public bool AdoptNames { get; set; } = true;

    /// <summary>How many levels Generate adds, as typed.</summary>
    public string Count { get; set; } = "4";

    /// <summary>Storey height in millimetres, as typed.</summary>
    public string StoreyHeightMm { get; set; } = "3000";

    /// <summary>Continue the model's own naming (else use <see cref="Template"/>).</summary>
    public bool NamingFollow { get; set; } = true;

    /// <summary>Generate's naming template.</summary>
    public string Template { get; set; } = "Level {n}";

    /// <summary>Generate's first index, as typed; empty carries on from the model.</summary>
    public string StartIndex { get; set; } = string.Empty;

    /// <summary>Editing an elevation pushes the levels above it.</summary>
    public bool PushAbove { get; set; }

    /// <summary>Drag snap: 0 = 1 mm, 1 = 5, 2 = 10, 3 = 25, 4 = 50, 5 = 100 mm.</summary>
    public int SnapIndex { get; set; } = 2;

    /// <summary>Rename prefix.</summary>
    public string Prefix { get; set; } = string.Empty;

    /// <summary>Rename suffix.</summary>
    public string Suffix { get; set; } = string.Empty;

    /// <summary>Rename find text.</summary>
    public string Find { get; set; } = string.Empty;

    /// <summary>Rename replacement text.</summary>
    public string Replace { get; set; } = string.Empty;

    /// <summary>Rename case: 0 keep, 1 upper, 2 lower, 3 title.</summary>
    public int CaseIndex { get; set; }

    /// <summary>Rename only the ticked rows (else every level).</summary>
    public bool ScopeSelected { get; set; } = true;

    /// <summary>Rename by renumbering from <see cref="RenameTemplate"/>.</summary>
    public bool RenameUseTemplate { get; set; }

    /// <summary>Renumbering template.</summary>
    public string RenameTemplate { get; set; } = "{nn} {ORDINAL} FLOOR";

    /// <summary>Renumbering start, as typed.</summary>
    public string RenameStart { get; set; } = "1";

    /// <summary>Give new levels plan views.</summary>
    public bool CreateViews { get; set; }

    /// <summary>Ticked view types, by display name ("Structural Plan  ·  StructuralPlan").</summary>
    public IList<string> ViewTypeNames { get; set; } = [];

    /// <summary>View template for new views, by name; empty for none.</summary>
    public string ViewTemplateName { get; set; } = string.Empty;
}
