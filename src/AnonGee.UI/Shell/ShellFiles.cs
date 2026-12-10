using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using AnonGee.Core.Diagnostics;

namespace AnonGee.UI.Shell;

/// <summary>Opens files the way Explorer does, for tools that hand their output to the user.</summary>
public static class ShellFiles
{
    /// <summary>
    /// Opens <paramref name="path"/> in its default program (a workbook in Excel).
    /// Never throws: a missing program or file is logged and reported as false.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <param name="tool">Tool name for the log line.</param>
    public static bool TryOpen(string path, string tool)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            FileLog.Error($"{tool}: could not open {path}", ex);
            return false;
        }
    }
}
