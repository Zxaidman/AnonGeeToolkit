using System.Runtime.InteropServices;
using AnonGee.Core.Product;
using AnonGee.UI.Shell;
using AnonGee.UI.Status;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnonGee.UI.About;

/// <summary>The About window: which AnonGee this is, and what it runs on.</summary>
public sealed partial class AboutViewModel : ObservableObject
{
    private readonly ProductVersion _version;

    [ObservableProperty]
    private StatusMessage? _status;

    /// <summary>Creates the view model.</summary>
    /// <param name="version">The installed add-in's version.</param>
    /// <param name="revit">Revit's name, update and build, for example "Autodesk Revit 2025.4 (25.4.0.32)".</param>
    public AboutViewModel(ProductVersion version, string revit)
    {
        _version = version ?? throw new ArgumentNullException(nameof(version));
        Revit = revit ?? throw new ArgumentNullException(nameof(revit));
    }

    /// <summary>The semantic version.</summary>
    public string Version => _version.Number;

    /// <summary>"Pre-release" for a test version; null (no tag) for a normal one.</summary>
    public string? Channel => _version.IsPreRelease ? "Pre-release" : null;

    /// <summary>The git commit it was built from.</summary>
    public string Build => _version.Build.Length > 0 ? _version.Build : "unknown";

    /// <summary>The Revit it runs in.</summary>
    public string Revit { get; }

    /// <summary>The .NET it runs on.</summary>
    public string Runtime { get; } = RuntimeInformation.FrameworkDescription;

    /// <summary>Everything above as plain text, with the full build string, for a problem report.</summary>
    public string Details => string.Join(Environment.NewLine, $"AnonGee {_version.Full}", Revit, Runtime);

    /// <summary>Opens a web page or folder from <see cref="AboutLinks"/>.</summary>
    [RelayCommand]
    private void Open(string target) =>
        Status = ShellFiles.TryOpen(target, "About") ? null : StatusMessage.Error("Could not open it.");
}
