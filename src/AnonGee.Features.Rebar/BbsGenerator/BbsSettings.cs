using AnonGee.Core.Rebar;

namespace AnonGee.Features.Rebar.BbsGenerator;

/// <summary>The BBS Generator's remembered inputs (one JSON file under %APPDATA%\AnonGee\settings).</summary>
/// <remarks>
/// Same keys and defaults as the pyRevit tool's <c>bbs_generator_config.json</c>, except the
/// organisation default: "Both", because that is what every pyRevit export actually produced.
/// </remarks>
public sealed class BbsSettings
{
    /// <summary>Settings key.</summary>
    public const string Key = "BbsGenerator";

    /// <summary>Standard short key: IS, BS or ACI.</summary>
    public string Standard { get; set; } = nameof(RebarStandardKind.IS);

    /// <summary>Bar mark parameter candidates.</summary>
    public string ParamMark { get; set; } = "Mark, Bar Mark, BarMark, Rebar Mark";

    /// <summary>Bar type parameter candidates.</summary>
    public string ParamType { get; set; } = "Bar Type, BarType, Rebar Type, Comments";

    /// <summary>Level parameter candidates.</summary>
    public string ParamLevel { get; set; } = "SCHEDULE_LEVEL_PARAM, LEVEL_V, Level";

    /// <summary>Cutting length parameter candidates.</summary>
    public string ParamLength { get; set; } = "Length of each bar, Bar Length, Cut Length, Cutting Length, Length";

    /// <summary>Quantity parameter candidates.</summary>
    public string ParamQuantity { get; set; } = "Quantity, Number of Bars, NumberOfBarPositions, Rebar Quantity";

    /// <summary>Shape override parameter candidates.</summary>
    public string ParamShape { get; set; } = "Shape";

    /// <summary>Member type parameter candidates.</summary>
    public string ParamMember { get; set; } = "Partition, ID_LIC, ID_V";

    /// <summary>Detail parameter candidates.</summary>
    public string ParamDetail { get; set; } = "ITEM_V";

    /// <summary>Add the Unit Wt column.</summary>
    public bool ShowUnitWeight { get; set; }

    /// <summary>Export a PDF too.</summary>
    public bool ExportPdf { get; set; }

    /// <summary>Compare with the previous export.</summary>
    public bool RevisionTracking { get; set; } = true;

    /// <summary>Write the BBS sheet.</summary>
    public bool BbsSheet { get; set; } = true;

    /// <summary>Write the Calculation sheet.</summary>
    public bool CalculationSheet { get; set; } = true;

    /// <summary>Write the Summary sheet.</summary>
    public bool SummarySheet { get; set; } = true;

    /// <summary>Project name.</summary>
    public string ProjectName { get; set; } = string.Empty;

    /// <summary>Drawing number.</summary>
    public string DrawingNo { get; set; } = string.Empty;

    /// <summary>Prepared by.</summary>
    public string PreparedBy { get; set; } = string.Empty;

    /// <summary>Revision.</summary>
    public string Revision { get; set; } = "A";

    /// <summary>Previous export to compare with.</summary>
    public string PreviousBbsPath { get; set; } = string.Empty;

    /// <summary>Output folder.</summary>
    public string OutputFolder { get; set; } = string.Empty;

    /// <summary>Scope.</summary>
    public BbsScope Scope { get; set; } = BbsScope.WholeModel;

    /// <summary>BBS sheet organisation.</summary>
    public BbsOrganization Organization { get; set; } = BbsOrganization.Both;
}
