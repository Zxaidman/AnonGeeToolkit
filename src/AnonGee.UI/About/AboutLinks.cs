using AnonGee.Core.Diagnostics;

namespace AnonGee.UI.About;

/// <summary>What the About window opens. Only pages that exist.</summary>
public static class AboutLinks
{
    /// <summary>The project page, with the README.</summary>
    public const string Project = "https://github.com/Zxaidman/AnonGeeToolkit";

    /// <summary>What changed in each version, and its installer.</summary>
    public const string Releases = Project + "/releases";

    /// <summary>Where to report a problem or ask for something.</summary>
    public const string Issues = Project + "/issues";

    /// <summary>The licence.</summary>
    public const string License = Project + "/blob/main/LICENSE";

    /// <summary>The folder with the add-in's log files, to attach to a problem report.</summary>
    public static string Logs => FileLog.Directory;
}
