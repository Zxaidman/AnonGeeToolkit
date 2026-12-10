using System.IO;
using System.Reflection;
using AnonGee.Core.Diagnostics;

namespace AnonGee.App.Hosting;

/// <summary>
/// Finds this add-in's own dependencies in its folder when .NET cannot.
/// </summary>
/// <remarks>
/// Revit loads the add-in DLL from its folder, but assemblies requested later (for
/// example while WPF loads a window's XAML) may be probed only in Revit's own
/// folder. This handler answers for files that exist next to AnonGee.App.dll and
/// nothing else, so it cannot hijack another add-in's resolution.
/// </remarks>
internal static class DependencyResolver
{
    private static readonly string Folder =
        Path.GetDirectoryName(typeof(DependencyResolver).Assembly.Location) ?? string.Empty;

    private static bool _installed;

    /// <summary>Hooks the resolver once.</summary>
    public static void Install()
    {
        if (_installed)
        {
            return;
        }

        AppDomain.CurrentDomain.AssemblyResolve += Resolve;
        _installed = true;
    }

    /// <summary>Unhooks the resolver at shutdown.</summary>
    public static void Uninstall()
    {
        AppDomain.CurrentDomain.AssemblyResolve -= Resolve;
        _installed = false;
    }

    private static Assembly? Resolve(object? sender, ResolveEventArgs args)
    {
        var name = new AssemblyName(args.Name).Name;
        if (string.IsNullOrEmpty(name) || name.EndsWith(".resources", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var candidate = Path.Combine(Folder, name + ".dll");
        if (!File.Exists(candidate))
        {
            return null;
        }

        FileLog.Info($"Resolved {name} from the AnonGee folder");
        return Assembly.LoadFrom(candidate);
    }
}
