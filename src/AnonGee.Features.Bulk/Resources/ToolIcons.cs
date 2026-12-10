using System.Windows.Media;
using AnonGee.UI.Imaging;

namespace AnonGee.Features.Bulk.Resources;

/// <summary>Ribbon and window icons of the Bulk tools, embedded under Resources/Icons/&lt;ToolKey&gt;/.</summary>
public static class ToolIcons
{
    /// <summary>The assembly that holds the icons, for the ribbon's pack URIs.</summary>
    public const string AssemblyName = "AnonGee.Features.Bulk";

    /// <summary>The icon of <paramref name="toolKey"/> at <paramref name="size"/> px, or null if missing.</summary>
    public static ImageSource? Load(string toolKey, int size, bool dark = false) =>
        IconLoader.Load(AssemblyName, toolKey, size, dark);
}
