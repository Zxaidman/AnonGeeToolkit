using System.Text;
using System.Windows;
using AnonGee.Core.Results;
using AnonGee.UI.Controls;
using AnonGee.UI.Status;

namespace AnonGee.UI.Dialogs;

/// <summary>Shows a <see cref="RunReport"/>: what a run did and what failed.</summary>
public partial class ReportWindow
{
    /// <summary>How many failures are listed in the window (the copy has them all).</summary>
    public const int MaxFailuresShown = 200;

    private readonly RunReport _report;

    /// <summary>Creates the window.</summary>
    public ReportWindow(RunReport report)
    {
        _report = report ?? throw new ArgumentNullException(nameof(report));
        InitializeComponent();
        Title = report.Title;
        Frame.Header = report.Title;
        Frame.Accent = report.Outcome switch
        {
            RunOutcome.Failed => ToolAccent.Danger,
            RunOutcome.Partial => ToolAccent.Danger,
            RunOutcome.NothingToDo => ToolAccent.Neutral,
            _ => ToolAccent.Primary,
        };
        Frame.Status = report.Outcome switch
        {
            RunOutcome.Success => StatusMessage.Success("Done"),
            RunOutcome.Partial => StatusMessage.Error($"{report.Failures.Count} failed"),
            RunOutcome.Failed => StatusMessage.Error("Nothing was changed"),
            _ => StatusMessage.Info("Nothing to do"),
        };
        HeadlineText.Text = report.Headline;
        HeadlineText.Visibility = report.Headline.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        FactsList.ItemsSource = report.Facts.Select(f => Tuple.Create(f.Label, f.Value)).ToList();

        var body = new StringBuilder();
        foreach (var line in report.Details)
        {
            body.AppendLine(line);
        }

        if (report.Failures.Count > 0)
        {
            if (body.Length > 0)
            {
                body.AppendLine();
            }

            body.Append("Failures (").Append(report.Failures.Count).AppendLine("):");
            foreach (var line in report.Failures.Take(MaxFailuresShown))
            {
                body.Append("  • ").AppendLine(line);
            }

            if (report.Failures.Count > MaxFailuresShown)
            {
                body.Append("  … and ").Append(report.Failures.Count - MaxFailuresShown).AppendLine(" more (use Copy).");
            }
        }

        BodyText.Text = body.ToString().TrimEnd();
        BodyText.Visibility = BodyText.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnCopyClick(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText($"{_report.Title}\n\n{_report.ToText(int.MaxValue)}");
            Frame.Status = StatusMessage.Success("Copied");
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            Frame.Status = StatusMessage.Error("The clipboard is busy; try again.");
        }
    }
}
