namespace AnonGee.UI.Windows;

/// <summary>Supplies the native handle of the host's main window (Revit's).</summary>
/// <remarks>
/// Keeps this project free of Revit references: the application layer implements it
/// with <c>UIControlledApplication.MainWindowHandle</c>.
/// </remarks>
public interface IOwnerWindowProvider
{
    /// <summary>The handle tool windows are owned by, or <see cref="IntPtr.Zero"/> if unknown.</summary>
    IntPtr OwnerHandle { get; }
}
