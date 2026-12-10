using System.Windows;
using AnonGee.UI.Windows;

namespace AnonGee.UI.Tests;

/// <summary>Shows a window or control far off screen, lays it out, then closes it.</summary>
internal static class Offscreen
{
    /// <summary>A 1920×1080 screen less a 40 DIP taskbar: the size the window types are checked at.</summary>
    public static readonly Size Desktop = new(1920, 1040);

    /// <summary>A 1366×768 laptop less its taskbar.</summary>
    public static readonly Size Laptop = new(1366, 728);

    /// <param name="content">A window, or a control to host in a plain ToolWindow.</param>
    /// <param name="workArea">Screen to size a <see cref="ToolWindow"/> for; default <see cref="Desktop"/>.</param>
    /// <param name="inspect">Runs while the window is shown and laid out.</param>
    public static void Show(object content, Size? workArea = null, Action<Window>? inspect = null)
    {
        var window = content as Window ?? new ToolWindow { Content = content };
        if (window is ToolWindow tool)
        {
            tool.ApplyKind(workArea ?? Desktop); // the same screen on every CI machine
        }

        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = -20000;
        window.Top = -20000;
        window.ShowActivated = false;
        window.ShowInTaskbar = false;
        try
        {
            window.Show();
            if (window is ToolWindow { Kind: not WindowKind.Unset } sized && window.Content is FrameworkElement frame)
            {
                // Windows will not make a window larger than the machine's screen, and CI
                // screens are small (1024x768). Lay the content out at the size the window
                // type gives on the screen being simulated, whatever the window got.
                // (Window.Width itself is coerced down to the screen, so use the table.)
                var size = WindowKinds.SizeFor(sized.Kind, workArea ?? Desktop);
                frame.Width = size.Width - sized.BorderThickness.Left - sized.BorderThickness.Right;
                frame.Height = size.Height - sized.BorderThickness.Top - sized.BorderThickness.Bottom;
            }

            window.UpdateLayout();
            Sta.Pump();
            inspect?.Invoke(window);
        }
        finally
        {
            window.Close();
        }
    }
}
