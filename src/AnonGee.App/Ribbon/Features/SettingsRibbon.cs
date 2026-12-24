using AnonGee.App.About;
using AnonGee.App.Settings;
using AnonGee.Core.Product;

namespace AnonGee.App.Ribbon.Features;

/// <summary>Ribbon buttons about the add-in itself. <see cref="RibbonLayout"/> places them.</summary>
internal static class SettingsRibbon
{
    public static ButtonEntry Settings { get; } = new(SettingsCommand.ToolKey, "Settings", typeof(SettingsCommand),
        "Light or dark windows for every AnonGee tool.",
        "Follow Revit uses the same theme as Revit. Light and Dark stay as chosen. Open windows change at once.",
        "AnonGee.App");

    /// <summary>Its tooltip already names the version, so hovering is enough to check it.</summary>
    public static ButtonEntry About { get; } = new(AboutCommand.ToolKey, "About", typeof(AboutCommand),
        $"AnonGee {ProductVersion.Parse(AnonGeeApplication.Version).Number}",
        "The installed version and build, the Revit and .NET it runs on, release notes and where to report a problem.",
        "AnonGee.App");
}
