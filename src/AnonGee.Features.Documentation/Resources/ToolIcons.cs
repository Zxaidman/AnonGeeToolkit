using System.Windows.Media;
using AnonGee.UI.Imaging;

namespace AnonGee.Features.Documentation.Resources;

/// <summary>Icons embedded in this assembly (see <see cref="IconLoader"/> for the file convention).</summary>
public static class ToolIcons
{
    /// <summary>This assembly's name, as pack URIs need it.</summary>
    public const string AssemblyName = "AnonGee.Features.Documentation";

    /// <summary>Loads the icon for <paramref name="toolKey"/> at <paramref name="size"/> pixels.</summary>
    public static ImageSource? Load(string toolKey, int size, bool dark = false) =>
        IconLoader.Load(AssemblyName, toolKey, size, dark);
}
