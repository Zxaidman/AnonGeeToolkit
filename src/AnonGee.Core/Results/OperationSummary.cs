using System.Globalization;
using AnonGee.Core.Text;

namespace AnonGee.Core.Results;

/// <summary>
/// The outcome of a bulk change: how many items changed and how many were left alone.
/// </summary>
/// <param name="Done">Items changed.</param>
/// <param name="Skipped">Items Revit refused (locked, in use, duplicate name).</param>
public sealed record OperationSummary(int Done, int Skipped)
{
    /// <summary>A one-line message such as "Deleted 4 line styles (1 skipped: locked or in use)".</summary>
    /// <param name="verb">Past tense verb, for example "Deleted".</param>
    /// <param name="noun">Singular noun, for example "line style".</param>
    /// <param name="skipReason">Why items are skipped, for example "locked or in use".</param>
    public string Describe(string verb, string noun, string skipReason)
    {
        var message = $"{verb} {Plural.Of(Done, noun)}";
        return Skipped == 0
            ? message
            : string.Create(CultureInfo.InvariantCulture, $"{message} ({Skipped} skipped: {skipReason})");
    }
}
