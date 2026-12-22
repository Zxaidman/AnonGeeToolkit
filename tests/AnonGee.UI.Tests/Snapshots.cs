using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AnonGee.UI.Tests;

/// <summary>Saves rendered controls as PNG files in the ANONGEE_UI_SNAPSHOTS folder, when that is set.</summary>
internal static class Snapshots
{
    public static string? Directory =>
        Environment.GetEnvironmentVariable("ANONGEE_UI_SNAPSHOTS") is { Length: > 0 } dir ? dir : null;

    /// <param name="content">A laid-out element.</param>
    /// <param name="name">File name without extension.</param>
    /// <param name="scale">Windows display scale to draw at: 1 is 100 %, 1.5 is 150 %.</param>
    public static void Save(FrameworkElement content, string name, double scale = 1)
    {
        if (Directory is not { } dir)
        {
            return;
        }

        System.IO.Directory.CreateDirectory(dir);
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(content.ActualWidth * scale), (int)Math.Ceiling(content.ActualHeight * scale),
            96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(content);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(Path.Combine(dir, name + ".png"));
        encoder.Save(stream);
    }
}
