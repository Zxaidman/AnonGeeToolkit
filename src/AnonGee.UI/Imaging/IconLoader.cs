using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AnonGee.UI.Imaging;

/// <summary>
/// Loads tool icons embedded as WPF resources in a feature assembly.
/// </summary>
/// <remarks>
/// Convention: <c>Resources/Icons/&lt;ToolKey&gt;/icon-16.png</c> and <c>icon-32.png</c>,
/// with optional <c>icon.dark-16.png</c> / <c>icon.dark-32.png</c> for Revit's dark
/// theme. Generate them with tools/icons/make_ribbon_icons.py from the 96 px masters
/// in assets/brand/icons.
/// </remarks>
public static class IconLoader
{
    /// <summary>Loads the icon for <paramref name="toolKey"/> from <paramref name="assemblyName"/>.</summary>
    /// <param name="assemblyName">The feature assembly, for example "AnonGee.Features.Essentials".</param>
    /// <param name="toolKey">Icon folder, for example "BulkDelete.LineStyles".</param>
    /// <param name="size">16 (small and stacked buttons) or 32 (large buttons, windows).</param>
    /// <param name="dark">Prefer the dark-theme variant when the tool has one.</param>
    /// <returns>A frozen image, or <c>null</c> when the file is missing; Revit then shows text only.</returns>
    public static ImageSource? Load(string assemblyName, string toolKey, int size, bool dark = false)
    {
        ArgumentException.ThrowIfNullOrEmpty(assemblyName);
        ArgumentException.ThrowIfNullOrEmpty(toolKey);

        if (dark && TryLoad(assemblyName, $"{toolKey}/icon.dark-{size}.png") is { } darkImage)
        {
            return darkImage;
        }

        return TryLoad(assemblyName, $"{toolKey}/icon-{size}.png");
    }

    private static BitmapImage? TryLoad(string assemblyName, string relative)
    {
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.UriSource = new Uri($"pack://application:,,,/{assemblyName};component/Resources/Icons/{relative}", UriKind.Absolute);
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (System.IO.IOException)
        {
            return null;
        }
    }
}
