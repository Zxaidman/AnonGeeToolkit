using AnonGee.App.Settings;

namespace AnonGee.App.Ribbon.Features;

/// <summary>Ribbon button of the add-in's own settings. <see cref="RibbonLayout"/> places it.</summary>
internal static class SettingsRibbon
{
    public static ButtonEntry Settings { get; } = new(SettingsCommand.ToolKey, "Settings", typeof(SettingsCommand),
        "Light or dark windows for every AnonGee tool.",
        "Follow Revit uses the same theme as Revit. Light and Dark stay as chosen. Open windows change at once.",
        "AnonGee.App");
}
