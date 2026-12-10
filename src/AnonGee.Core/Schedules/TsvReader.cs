using System.Text;

namespace AnonGee.Core.Schedules;

/// <summary>
/// Reads the tab-separated text Revit writes for <c>ViewSchedule.Export</c> (double-quote
/// text qualifier).
/// </summary>
public static class TsvReader
{
    private static readonly Encoding StrictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Splits one line on tabs, honouring double-quoted fields and "" escapes.</summary>
    public static IReadOnlyList<string> ParseLine(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        var fields = new List<string>();
        var buffer = new StringBuilder();
        var inQuotes = false;
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (ch == '"')
            {
                if (inQuotes && i + 1 < line.Length && line[i + 1] == '"')
                {
                    buffer.Append('"');
                    i++;
                    continue;
                }

                inQuotes = !inQuotes;
            }
            else if (ch == '\t' && !inQuotes)
            {
                fields.Add(buffer.ToString());
                buffer.Clear();
            }
            else
            {
                buffer.Append(ch);
            }
        }

        fields.Add(buffer.ToString());
        return fields;
    }

    /// <summary>Every line of <paramref name="text"/>, parsed. A trailing newline adds no empty row.</summary>
    public static IReadOnlyList<IReadOnlyList<string>> ParseText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var rows = new List<IReadOnlyList<string>>();
        using var reader = new StringReader(text);
        while (reader.ReadLine() is { } line)
        {
            rows.Add(ParseLine(line));
        }

        return rows;
    }

    /// <summary>
    /// Decodes the exported file: UTF-8 (with or without BOM) first, then Windows-1252, then
    /// Latin-1, the same fallbacks the pyRevit tool tried.
    /// </summary>
    public static string Decode(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        var start = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
        try
        {
            return StrictUtf8.GetString(bytes, start, bytes.Length - start);
        }
        catch (DecoderFallbackException)
        {
            // Not UTF-8: an older export in the ANSI code page.
        }

        try
        {
            return CodePagesEncodingProvider.Instance.GetEncoding(1252)?.GetString(bytes) ?? Encoding.Latin1.GetString(bytes);
        }
        catch (ArgumentException)
        {
            return Encoding.Latin1.GetString(bytes);
        }
    }
}
