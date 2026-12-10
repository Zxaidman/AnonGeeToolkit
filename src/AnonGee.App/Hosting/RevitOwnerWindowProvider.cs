using AnonGee.UI.Windows;

namespace AnonGee.App.Hosting;

/// <summary>Supplies Revit's main window handle to the window manager.</summary>
internal sealed class RevitOwnerWindowProvider(IntPtr handle) : IOwnerWindowProvider
{
    /// <inheritdoc />
    public IntPtr OwnerHandle { get; } = handle;
}
