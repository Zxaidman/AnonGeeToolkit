using AnonGee.Core.Dimensions;
using AnonGee.Core.Units;

namespace AnonGee.Revit.Annotation;

/// <summary>How <see cref="SelfDimensioner.DimensionDatums(IEnumerable{Autodesk.Revit.DB.DatumPlane}, DatumStringOptions)"/> lays out strings.</summary>
/// <param name="Inset">How far in from the datum ends the chain string sits, in feet.</param>
/// <param name="BothEnds">Strings at both ends of the datums instead of the far end only.</param>
/// <param name="Overall">Adds an overall (first to last) string when there are 3+ datums.</param>
/// <param name="OverallGap">Gap between the chain and the overall string, in feet.</param>
public sealed record DatumStringOptions(double Inset, bool BothEnds, bool Overall, double OverallGap)
{
    /// <summary>AutoDIM's behaviour: one chain, 300 mm in from the far end, no overall string.</summary>
    public static DatumStringOptions Default { get; } =
        new(Length.MmToFeet(SelfDimensionRules.OffsetMm), BothEnds: false, Overall: false, OverallGap: 0.0);
}
