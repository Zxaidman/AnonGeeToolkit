using System.Windows;
using AnonGee.UI.Windows;

namespace AnonGee.UI.Tests;

/// <summary>Shows a window or control far off screen, lays it out, then closes it.</summary>
internal static class Offscreen
{
    public static void Show(object content)
    {
        var window = content as Window ?? new ToolWindow { Content = content };
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = -20000;
        window.Top = -20000;
        window.ShowActivated = false;
        window.ShowInTaskbar = false;
        try
        {
            window.Show();
            window.UpdateLayout();
            Sta.Pump();
        }
        finally
        {
            window.Close();
        }
    }
}
