using System.Globalization;
using System.IO;
using AnonGee.Core.Structural;

namespace AnonGee.Core.Inp;

/// <summary>
/// Reads the Columns, Beams and Slabs sections of a PLANWIN / FRAMEWIN .inp file.
/// </summary>
/// <remarks>
/// <para>Ported from <c>parser_service.py</c> (BIM Generation) and <c>load_inp</c> (FramewinToBIM),
/// which were two copies of one reader; this is the one both tools now use. Where the copies
/// differed the more careful one is kept: a block whose value line is not a number is skipped
/// rather than read as 0, and comment lines after a block are passed over.</para>
/// <para>The layout, per section: a heading line (<c>Columns</c>), an optional count, then
/// blocks of <c>name</c>, <c>value</c>, and four <c>x,y,z</c> lines in metres. Lines starting
/// with <c>*</c>, <c>#</c> or <c>-</c> are comments; a line of ten dashes or the next heading
/// ends the section. A block without exactly four corners is dropped.</para>
/// <para>What the value means: a column's height (the top is the base Z plus its absolute
/// value), a beam's top elevation, a slab's top elevation. The corners are recorded at the
/// bottom face, so a slab's thickness is its top minus its lowest corner.</para>
/// </remarks>
public static class InpParser
{
    /// <summary>The section headings, in file order.</summary>
    public static readonly IReadOnlyList<string> Sections = ["Columns", "Beams", "Slabs", "Walls"];

    /// <summary>Reads a file. Throws <see cref="IOException"/> when it cannot be read.</summary>
    public static InpModel ParseFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return Parse(File.ReadLines(path));
    }

    /// <summary>Reads the lines of a file (blank lines are ignored, every line is trimmed).</summary>
    public static InpModel Parse(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var text = lines.Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        var columns = Section(text, "Columns", ["Beams", "Slabs", "Walls"])
            .Select(b => new InpColumn(b.Name, b.Points[0].Z, b.Points[0].Z + Math.Abs(b.Value), b.Points))
            .ToList();
        var beams = Section(text, "Beams", ["Slabs", "Walls"])
            .Select(b => new InpBeam(b.Name, b.Value, b.Points))
            .ToList();
        var slabs = Section(text, "Slabs", ["Walls"])
            .Select(b => new InpSlab(b.Name, b.Value, b.Points.Min(p => p.Z), b.Points))
            .ToList();
        return new InpModel(columns, beams, slabs);
    }

    /// <summary>One section's blocks.</summary>
    internal static List<(string Name, double Value, IReadOnlyList<Point3> Points)> Section(IReadOnlyList<string> lines, string heading, IReadOnlyList<string> stops)
    {
        var index = 0;
        while (index < lines.Count && lines[index] != heading)
        {
            index++;
        }

        index++;
        if (index < lines.Count && int.TryParse(lines[index], NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
        {
            index++; // The element count.
        }

        var blocks = new List<(string, double, IReadOnlyList<Point3>)>();
        while (index < lines.Count)
        {
            var line = lines[index];
            if (stops.Contains(line) || line.StartsWith("----------", StringComparison.Ordinal))
            {
                break;
            }

            if (IsComment(line) || TryPoint(line, out _) || TryNumber(line, out _))
            {
                index++;
                continue;
            }

            var name = line;
            index++;
            if (index >= lines.Count)
            {
                break;
            }

            if (!TryNumber(lines[index], out var value))
            {
                continue; // A name with no value: not a block. Read the next line afresh.
            }

            index++;
            var points = new List<Point3>();
            while (index < lines.Count && points.Count < 4)
            {
                if (TryPoint(lines[index], out var point))
                {
                    points.Add(point);
                    index++;
                }
                else if (IsComment(lines[index]))
                {
                    index++;
                }
                else
                {
                    break;
                }
            }

            while (index < lines.Count && IsComment(lines[index]))
            {
                index++;
            }

            if (points.Count == 4)
            {
                blocks.Add((name, value, points));
            }
        }

        return blocks;
    }

    /// <summary>A comment line.</summary>
    public static bool IsComment(string line) =>
        line.StartsWith('*') || line.StartsWith('#') || line.StartsWith('-');

    /// <summary>An <c>x,y,z</c> line.</summary>
    public static bool TryPoint(string line, out Point3 point)
    {
        point = default;
        var parts = (line ?? string.Empty).Split(',');
        if (parts.Length != 3)
        {
            return false;
        }

        if (TryNumber(parts[0], out var x) && TryNumber(parts[1], out var y) && TryNumber(parts[2], out var z))
        {
            point = new Point3(x, y, z);
            return true;
        }

        return false;
    }

    private static bool TryNumber(string text, out double value) =>
        double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
}
