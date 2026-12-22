using System.Text.Json.Serialization;

namespace AnonGee.UI.Appearance;

/// <summary>The user's choice of light or dark.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<AppearanceMode>))]
public enum AppearanceMode
{
    /// <summary>The same as Revit's own UI theme. The default.</summary>
    FollowRevit,

    /// <summary>Always light.</summary>
    Light,

    /// <summary>Always dark.</summary>
    Dark,
}

/// <summary>What the Settings window saves, in <c>Appearance.json</c>.</summary>
public sealed class AppearanceSettings
{
    /// <summary>Light, dark, or the same as Revit.</summary>
    public AppearanceMode Theme { get; set; }
}
