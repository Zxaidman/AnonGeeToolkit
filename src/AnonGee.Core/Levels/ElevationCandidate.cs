namespace AnonGee.Core.Levels;

/// <summary>One piece of drawing text handed to the detector.</summary>
/// <param name="Text">The text as the drawing carries it (MTEXT codes and line breaks allowed).</param>
/// <param name="Source">Where it came from, shown in the table ("Text note", "DXF", "Pasted").</param>
/// <param name="X">Drawing x, if known. Not used by the detector; kept for the record.</param>
/// <param name="Y">
/// Drawing y in any consistent unit, if known. With three or more, the detector checks that
/// the written values climb with the text positions (see <see cref="ElevationDetector.CrossCheckPositions"/>).
/// </param>
public sealed record TextEntry(string Text, string Source = "", double? X = null, double? Y = null);

/// <summary>One detected level: a name, an elevation, how sure the detector is, and why.</summary>
/// <remarks>
/// Until <see cref="ElevationDetector.Detect"/> has settled the unit for the whole set,
/// <see cref="ElevationMm"/> holds the magnitude as written and <see cref="Unit"/> says
/// whether the text named its unit. Mutable on purpose: the pipeline refines candidates in place.
/// </remarks>
public sealed class ElevationCandidate
{
    /// <summary>Creates a candidate.</summary>
    public ElevationCandidate(string name, double elevationMm, string raw = "", int confidence = 0,
        IEnumerable<string>? reasons = null, string source = "")
    {
        Name = name ?? string.Empty;
        ElevationMm = elevationMm;
        Raw = raw ?? string.Empty;
        Confidence = confidence;
        Reasons = [.. reasons ?? []];
        Source = source ?? string.Empty;
    }

    /// <summary>The words around the number ("SECOND FLOOR FFL"), or empty.</summary>
    public string Name { get; set; }

    /// <summary>Elevation in millimetres once the unit is settled; the raw magnitude before that.</summary>
    public double ElevationMm { get; set; }

    /// <summary>The line the candidate was read from.</summary>
    public string Raw { get; set; }

    /// <summary>5 to 100: how strongly the line looked like a level mark.</summary>
    public int Confidence { get; set; }

    /// <summary>Why the confidence is what it is ("level keyword", "signed value", ...).</summary>
    public IList<string> Reasons { get; private set; }

    /// <summary>Where the text came from.</summary>
    public string Source { get; set; }

    /// <summary>Drawing x, if known.</summary>
    public double? X { get; set; }

    /// <summary>Drawing y, if known.</summary>
    public double? Y { get; set; }

    /// <summary>Unit key (mm, cm, m, ft, in, or ftin for an already-resolved feet-and-inches run), or null.</summary>
    public string? Unit { get; set; }

    /// <summary>True when the text itself named the unit.</summary>
    public bool ExplicitUnit { get; set; }

    /// <summary>True when the number carried a + / - / ± sign.</summary>
    public bool HasSign { get; set; }

    /// <summary>The elevation implied by the text's drawing position, once cross-checked.</summary>
    public double? PositionMm { get; set; }

    /// <summary>How many texts agreed on this level (1 when it was written once).</summary>
    public int Merged { get; set; } = 1;

    /// <summary>Replaces the reasons with a copy of <paramref name="reasons"/>.</summary>
    public void SetReasons(IEnumerable<string> reasons) => Reasons = [.. reasons];

    /// <inheritdoc />
    public override string ToString() =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Name} {ElevationMm:0.0}mm {Confidence}%");
}

/// <summary>Everything one detection run produced, plus the notes to show the user.</summary>
public sealed class DetectionResult
{
    /// <summary>The detected levels, lowest first, duplicates merged.</summary>
    public IList<ElevationCandidate> Candidates { get; } = [];

    /// <summary>The unit the whole set was read in.</summary>
    public string Unit { get; set; } = "mm";

    /// <summary>Why that unit was chosen.</summary>
    public string UnitReason { get; set; } = string.Empty;

    /// <summary>Lines for the detection summary.</summary>
    public IList<string> Notes { get; } = [];

    /// <summary>Lines that held nothing usable.</summary>
    public int Rejected { get; set; }

    /// <summary>Lines read.</summary>
    public int Scanned { get; set; }
}
