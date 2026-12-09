namespace AnonGee.Revit.Hosting;

/// <summary>
/// Holds the add-in's service provider for code Revit instantiates itself.
/// </summary>
/// <remarks>
/// Revit creates <c>IExternalCommand</c> classes through their parameterless
/// constructor, so they cannot receive dependencies by injection. They ask here
/// instead; everything else (windows, view models, services) gets its dependencies
/// through constructors. Set once in <c>OnStartup</c>.
/// </remarks>
public static class ServiceHost
{
    private static IServiceProvider? _provider;

    /// <summary>The provider. Throws if the add-in did not start.</summary>
    public static IServiceProvider Provider =>
        _provider ?? throw new InvalidOperationException("AnonGee did not start correctly. See the log in %LOCALAPPDATA%\\AnonGee\\logs.");

    /// <summary>Called once by the application at start-up.</summary>
    public static void Initialize(IServiceProvider provider) =>
        _provider = provider ?? throw new ArgumentNullException(nameof(provider));
}
