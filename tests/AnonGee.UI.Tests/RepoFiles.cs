using System.IO;

namespace AnonGee.UI.Tests;

/// <summary>Finds the repository's source files from the test output folder.</summary>
internal static class RepoFiles
{
    public static string Root { get; } = FindRoot();

    /// <summary>Every tool XAML under src (theme dictionaries are tested separately).</summary>
    public static IEnumerable<string> ToolXaml() =>
        Directory.EnumerateFiles(Path.Combine(Root, "src"), "*.xaml", SearchOption.AllDirectories)
            .Where(static p => !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                            && !p.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                            && !p.Contains($"{Path.DirectorySeparatorChar}Themes{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Select(p => Path.GetRelativePath(Root, p).Replace('\\', '/'))
            .Order(StringComparer.Ordinal);

    /// <summary>The project (and assembly) name a src file belongs to: src/&lt;Project&gt;/...</summary>
    public static string ProjectOf(string relativePath) => relativePath.Split('/')[1];

    private static string FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AnonGee.sln")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("AnonGee.sln not found above " + AppContext.BaseDirectory);
    }
}
