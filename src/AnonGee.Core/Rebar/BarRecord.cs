using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace AnonGee.Core.Rebar;

/// <summary>One scheduled bar set: one Revit rebar element resolved against a standard.</summary>
/// <remarks>Ported from <c>core/bar_record.py</c>. Lengths are whole millimetres, weights kg.</remarks>
public sealed record BarRecord
{
    /// <summary>Bar mark (from the model, or generated: "B3-T12-01").</summary>
    public required string BarMark { get; init; }

    /// <summary>Host member name (its Mark, else its name).</summary>
    public required string MemberName { get; init; }

    /// <summary>Member type ("Beam", "Column", ... or the member parameter's value).</summary>
    public required string MemberType { get; init; }

    /// <summary>Level name, or "Unknown Level".</summary>
    public required string FloorLevel { get; init; }

    /// <summary>Bar type text ("T12" when no parameter gave one).</summary>
    public required string BarTypeName { get; init; }

    /// <summary>Bar diameter, mm.</summary>
    public required int DiameterMm { get; init; }

    /// <summary>Shape code in the standard.</summary>
    public required string ShapeCode { get; init; }

    /// <summary>Shape description.</summary>
    public required string ShapeDescription { get; init; }

    /// <summary>Dimensions A–E in mm, by label; absent labels are missing.</summary>
    public required IReadOnlyDictionary<string, int> Dimensions { get; init; }

    /// <summary>Cutting length of one bar, mm (0 when no length parameter was found).</summary>
    public required int CuttingLengthMm { get; init; }

    /// <summary>Estimated total bend deduction, mm.</summary>
    public required int BendDeductionMm { get; init; }

    /// <summary>Minimum bend diameter, mm.</summary>
    public required int BendDiameterMm { get; init; }

    /// <summary>Number of bars in the set.</summary>
    public required int NumberOfBars { get; init; }

    /// <summary>Cutting length × number of bars, mm.</summary>
    public required long TotalLengthMm { get; init; }

    /// <summary>Unit weight, kg/m.</summary>
    public required double UnitWeightKgPerM { get; init; }

    /// <summary>Total weight, kg, rounded to 3 places.</summary>
    public required double TotalWeightKg { get; init; }

    /// <summary>Standard short key ("IS").</summary>
    public required string Standard { get; init; }

    /// <summary>The Revit element id.</summary>
    public required long ElementId { get; init; }

    /// <summary>Worked cutting-length formula for the calculation sheet.</summary>
    public required string Formula { get; init; }

    /// <summary>Free "detail" text from the model (ITEM_V and similar).</summary>
    public string BarDetail { get; init; } = string.Empty;

    /// <summary>Total length in metres.</summary>
    public double TotalLengthM => TotalLengthMm / 1000.0;

    /// <summary>"T12".</summary>
    public string DiameterLabel => DiameterLabelOf(DiameterMm);

    /// <summary>Dimension <paramref name="label"/>, or null.</summary>
    public int? Dim(string label) => Dimensions.TryGetValue(label, out var v) ? v : null;

    /// <summary>
    /// Fingerprint of what matters on a fabrication sheet, used to spot changed bars between
    /// two exports.
    /// </summary>
    /// <remarks>
    /// MD5 of the same JSON text Python's <c>json.dumps(..., sort_keys=True)</c> produced, so
    /// sidecars written by the pyRevit tool still compare as "same" after the move to C#.
    /// </remarks>
    public string RevisionHash => ComputeHash(this);

    /// <summary>"T{diameter}".</summary>
    public static string DiameterLabelOf(int diameterMm) => string.Create(CultureInfo.InvariantCulture, $"T{diameterMm}");

    private static string ComputeHash(BarRecord r)
    {
        // Keys in sorted order, Python's default separators (", " and ": ").
        var json = new StringBuilder("{");
        json.Append("\"bar_detail\": ").Append(PythonJson.Quote(r.BarDetail));
        json.Append(", \"bar_mark\": ").Append(PythonJson.Quote(r.BarMark));
        json.Append(", \"cutting_length\": ").Append(r.CuttingLengthMm.ToString(CultureInfo.InvariantCulture));
        json.Append(", \"diameter_mm\": ").Append(r.DiameterMm.ToString(CultureInfo.InvariantCulture));
        json.Append(", \"dimensions\": {");
        json.AppendJoin(", ", r.Dimensions.OrderBy(d => d.Key, StringComparer.Ordinal)
            .Select(d => PythonJson.Quote(d.Key) + ": " + d.Value.ToString(CultureInfo.InvariantCulture)));
        json.Append('}');
        json.Append(", \"member_name\": ").Append(PythonJson.Quote(r.MemberName));
        json.Append(", \"no_of_bars\": ").Append(r.NumberOfBars.ToString(CultureInfo.InvariantCulture));
        json.Append(", \"shape_code\": ").Append(PythonJson.Quote(r.ShapeCode));
        json.Append('}');

#pragma warning disable CA5351 // MD5 is a change fingerprint shared with the Python tool's files, not a security control.
        var hash = MD5.HashData(Encoding.UTF8.GetBytes(json.ToString()));
#pragma warning restore CA5351
#pragma warning disable CA1308 // Python's hexdigest() is lower case; sidecars compare the text.
        return Convert.ToHexString(hash).ToLowerInvariant();
#pragma warning restore CA1308
    }
}

/// <summary>Writes strings the way Python's <c>json.dumps</c> does with its defaults (ensure_ascii).</summary>
internal static class PythonJson
{
    public static string Quote(string? value)
    {
        var sb = new StringBuilder("\"");
        foreach (var c in value ?? string.Empty)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                case '\b': sb.Append("\\b"); break;
                case '\f': sb.Append("\\f"); break;
                default:
                    if (c is >= ' ' and <= '~')
                    {
                        sb.Append(c);
                    }
                    else
                    {
                        // Non-ASCII and control characters as \uXXXX (UTF-16 units, lower-case hex).
                        sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    }

                    break;
            }
        }

        return sb.Append('"').ToString();
    }
}
