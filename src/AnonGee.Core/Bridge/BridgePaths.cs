using System.IO;

namespace AnonGee.Core.Bridge;

/// <summary>
/// Where the bridge keeps its jobs: explicit override, machine-local default, roaming
/// fallback, home directory. The same order as <c>jobs.home()</c> and <c>startup.py</c>.
/// </summary>
/// <remarks>
/// The canonical location is <c>%LOCALAPPDATA%\Zxaidman\AnonGee\bridge</c>: runtime state for
/// one machine, not something to roam. <c>ANONGEE_BRIDGE_HOME</c> wins over everything so a
/// managed deployment or a test can point both ends of the bridge at one folder.
/// </remarks>
public static class BridgePaths
{
    /// <summary>The path parts under %LOCALAPPDATA%.</summary>
    public static readonly IReadOnlyList<string> LocalAppDataParts = ["Zxaidman", "AnonGee", "bridge"];

    /// <summary>The path parts under %APPDATA%, used only without %LOCALAPPDATA%.</summary>
    public static readonly IReadOnlyList<string> AppDataParts = ["AnonGee", "bridge"];

    /// <summary>The path parts under the user's home, the last resort.</summary>
    public static readonly IReadOnlyList<string> HomeParts = [".anongee", "bridge"];

    /// <summary>
    /// The bridge home. <paramref name="environment"/> reads a variable (defaults to the
    /// process environment); <paramref name="userHome"/> is the home directory fallback.
    /// </summary>
    public static string Home(Func<string, string?>? environment = null, string? userHome = null)
    {
        environment ??= Environment.GetEnvironmentVariable;
        if (environment(BridgeContract.EnvironmentHome) is { Length: > 0 } explicitHome)
        {
            return explicitHome;
        }

        if (environment("LOCALAPPDATA") is { Length: > 0 } local)
        {
            return Path.Combine([local, .. LocalAppDataParts]);
        }

        if (environment("APPDATA") is { Length: > 0 } roaming)
        {
            return Path.Combine([roaming, .. AppDataParts]);
        }

        var home = userHome ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine([home, .. HomeParts]);
    }

    /// <summary>The outbox under <paramref name="root"/>.</summary>
    public static string Outbox(string root) => Path.Combine(root, BridgeContract.Outbox);

    /// <summary>The inbox under <paramref name="root"/>.</summary>
    public static string Inbox(string root) => Path.Combine(root, BridgeContract.Inbox);
}
