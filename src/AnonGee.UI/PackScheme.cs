using System.IO.Packaging;
using System.Net;

namespace AnonGee.UI;

/// <summary>
/// Makes sure <c>pack://</c> URIs work before AnonGee builds one.
/// </summary>
/// <remarks>
/// WPF registers the <c>pack</c> scheme lazily: with <c>System.Uri</c> when
/// <see cref="PackUriHelper"/> is first initialised, and with <see cref="WebRequest"/> when its
/// own resource loading first runs. A normal WPF app does both at start-up through its
/// <c>Application</c>; Revit add-ins have no <c>Application</c>, so whether it has happened
/// depends on what Revit, another add-in or an earlier window did first. Building a pack URI
/// too early fails with "Invalid URI: Invalid port specified", and loading one with "The URI
/// prefix is not recognized". Every AnonGee entry point that uses pack URIs calls
/// <see cref="EnsureRegistered"/> first, so start-up order no longer matters.
/// </remarks>
public static class PackScheme
{
    private static readonly object Gate = new();
    private static bool _done;

    /// <summary>Registers the pack scheme with <see cref="Uri"/> and <see cref="WebRequest"/>, once. Safe to call often.</summary>
    public static void EnsureRegistered()
    {
        if (Volatile.Read(ref _done))
        {
            return;
        }

        lock (Gate)
        {
            if (_done)
            {
                return;
            }

            // Let WPF do its own registration first. Reading these statics runs the static
            // constructors that a WPF Application normally triggers at start-up: Application's
            // (pack WebRequest factory, the "application" resource package) and BaseUriHelper's
            // and PackUriHelper's (the pack UriParser). No Application instance is created, so
            // Application.Current stays null in Revit. A const such as UriSchemePack would not do
            // this: the compiler inlines it.
            _ = System.Windows.Application.Current;
            _ = System.Windows.Navigation.BaseUriHelper.BaseUriProperty;
            _ = PackUriHelper.ComparePackUri(null, null);

            // Fallbacks, for a runtime where those constructors no longer do it.
            if (!UriParser.IsKnownScheme(PackUriHelper.UriSchemePack))
            {
                UriParser.Register(new GenericUriParser(GenericUriParserOptions.GenericAuthority), PackUriHelper.UriSchemePack, -1);
            }

            // BitmapImage and ResourceDictionary.Source fetch pack URIs through WebRequest.
            // RegisterPrefix returns false, and changes nothing, when WPF already did it.
#pragma warning disable SYSLIB0014 // WPF itself still resolves pack URIs through WebRequest.
            WebRequest.RegisterPrefix(PackUriHelper.UriSchemePack, new PackWebRequestFactory());
#pragma warning restore SYSLIB0014

            Volatile.Write(ref _done, true);
        }
    }

    /// <summary>The absolute pack URI of a resource compiled into <paramref name="assemblyName"/>.</summary>
    /// <param name="assemblyName">For example "AnonGee.UI".</param>
    /// <param name="path">Path inside the assembly, without a leading slash, for example "Themes/Theme.xaml".</param>
    public static Uri Component(string assemblyName, string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(assemblyName);
        ArgumentException.ThrowIfNullOrEmpty(path);
        EnsureRegistered();
        return new Uri($"pack://application:,,,/{assemblyName};component/{path.TrimStart('/')}", UriKind.Absolute);
    }
}
