using System.Globalization;
using System.Text;

namespace AnonGee.Core.Diagnostics;

/// <summary>
/// A small, thread-safe, append-only daily log under %LOCALAPPDATA%\AnonGee\logs.
/// </summary>
/// <remarks>
/// Deliberately not Microsoft.Extensions.Logging: one fewer assembly to clash with
/// other add-ins in Revit's process, and nothing here needs structured sinks.
/// Logging must never throw into Revit, so every failure is swallowed.
/// </remarks>
public static class FileLog
{
    private static readonly object Gate = new();

    /// <summary>The folder logs are written to.</summary>
    public static string Directory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AnonGee", "logs");

    /// <summary>Writes an informational line.</summary>
    public static void Info(string message) => Write("INFO", message, null);

    /// <summary>Writes an error line with the exception's full text.</summary>
    public static void Error(string message, Exception? exception = null) => Write("ERROR", message, exception);

    private static void Write(string level, string message, Exception? exception)
    {
        try
        {
            var now = DateTime.Now;
            var line = new StringBuilder()
                .Append(now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture))
                .Append(' ').Append(level).Append(' ').Append(message);
            if (exception is not null)
            {
                line.AppendLine().Append(exception);
            }

            lock (Gate)
            {
                System.IO.Directory.CreateDirectory(Directory);
                var file = Path.Combine(Directory, $"anongee-{now.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}.log");
                File.AppendAllText(file, line.AppendLine().ToString());
            }
        }
#pragma warning disable CA1031 // Logging is best effort and must never crash the host.
        catch (Exception)
#pragma warning restore CA1031
        {
        }
    }
}
