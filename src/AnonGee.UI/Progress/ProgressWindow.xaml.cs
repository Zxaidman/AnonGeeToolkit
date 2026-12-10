using System.Globalization;
using System.Windows;

namespace AnonGee.UI.Progress;

/// <summary>The window behind <see cref="ProgressService"/>. Not used directly by tools.</summary>
public partial class ProgressWindow
{
    private readonly CancellationTokenSource _cancel;
    private bool _workDone;

    /// <summary>Creates the window.</summary>
    internal ProgressWindow(string title, CancellationTokenSource cancel)
    {
        _cancel = cancel;
        InitializeComponent();
        Title = title;
        Frame.Header = title;
        Closing += (_, e) =>
        {
            if (!_workDone)
            {
                e.Cancel = true; // Closing mid-run means Cancel; the work closes the window when it stops.
                _cancel.Cancel();
            }
        };
    }

    /// <summary>Updates the bar and text.</summary>
    internal void Show(int done, int total, string? text)
    {
        Bar.IsIndeterminate = total <= 0;
        if (total > 0)
        {
            Bar.Maximum = total;
            Bar.Value = Math.Min(done, total);
            CountText.Text = string.Format(CultureInfo.CurrentCulture, "{0:N0} of {1:N0}", done, total);
        }

        if (text is not null)
        {
            StepText.Text = text;
        }
    }

    /// <summary>Closes the window once the work has finished.</summary>
    internal void Finish()
    {
        _workDone = true;
        Close();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        _cancel.Cancel();
        CancelButton.IsEnabled = false;
        StepText.Text = "Stopping after the current item...";
    }
}
