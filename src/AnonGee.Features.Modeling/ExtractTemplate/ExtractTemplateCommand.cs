using System.IO;
using System.Text;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.RcAutomation;
using AnonGee.Features.Modeling.Shared.Builders;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Hosting;
using AnonGee.UI.Dialogs;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Modeling.ExtractTemplate;

/// <summary>
/// Dev › Extract Template: writes what the open model contains (categories, families and types,
/// parameters by scope, levels and grids, views and sheets) to a Markdown file, so a template
/// can be read, diffed and argued with outside Revit.
/// </summary>
/// <remarks>
/// <para>Ported from <c>Dev.panel/col1.stack/Extract Template.pushbutton</c> (0.2.0). A one-shot
/// command: read, write, report. Read-only: no transaction, no undo step.</para>
/// <para>The file lands beside the model as "&lt;model&gt;-template.md", or, for a model never
/// saved, in %ANONGEE_BRIDGE_HOME% (else %APPDATA%\AnonGee\bridge) as "unsaved-template.md". It
/// is sorted throughout, so two runs over an unchanged model write the same file.</para>
/// </remarks>
[Transaction(TransactionMode.Manual)]
public sealed class ExtractTemplateCommand : AnonGeeCommand
{
    /// <summary>The tool key (icon).</summary>
    public const string ToolKey = "ExtractTemplate";

    /// <summary>What the file is called, beside the model it describes.</summary>
    public const string FileSuffix = "-template.md";

    private const string Title = "Extract Template";

    /// <inheritdoc />
    protected override string ToolName => Title;

    /// <inheritdoc />
    protected override Result Run(UIApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var dialogs = ServiceHost.Provider.GetRequiredService<IDialogService>();
        var document = app.RequireActiveDocument();
        var data = ModelInventory.Gather(document);
        var text = TemplateReport.Render(data);
        var target = Destination(document.PathName);
        try
        {
            if (Path.GetDirectoryName(target) is { Length: > 0 } folder)
            {
                Directory.CreateDirectory(folder);
            }

            File.WriteAllText(target, text.ReplaceLineEndings("\n"), new UTF8Encoding(false));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            FileLog.Error("Extract Template: report not written", ex);
            dialogs.Alert(Title, $"Could not write the report: {ex.Message}\n\nIt would have gone to:\n{target}", MessageKind.Error);
            return Result.Failed;
        }

        FileLog.Info($"Extract Template: written to {target}");
        dialogs.Alert(Title, Summary(data, target));
        return Result.Succeeded;
    }

    /// <summary>Beside the model, or in the bridge folder when it has never been saved.</summary>
    public static string Destination(string? modelPath)
    {
        if (!string.IsNullOrEmpty(modelPath))
        {
            return Path.ChangeExtension(modelPath, null) + FileSuffix;
        }

        var home = Environment.GetEnvironmentVariable("ANONGEE_BRIDGE_HOME");
        if (string.IsNullOrEmpty(home))
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            home = appData.Length > 0
                ? Path.Combine(appData, "AnonGee", "bridge")
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".anongee", "bridge");
        }

        return Path.Combine(home, "unsaved" + FileSuffix);
    }

    /// <summary>What was written, in a few lines.</summary>
    public static string Summary(TemplateData data, string target)
    {
        ArgumentNullException.ThrowIfNull(data);
        var types = data.Families.Sum(f => f.Types.Count);
        var counted = new List<string>();
        foreach (var (scope, rows) in new[] { ("shared", data.Parameters.Shared.Count), ("project", data.Parameters.Project.Count), ("global", data.Parameters.Global.Count) })
        {
            if (rows > 0)
            {
                counted.Add($"{rows} {scope}");
            }
        }

        var familyParameters = data.Parameters.Family.Sum(f => f.Parameters.Count);
        var lines = new List<string> { "Written to:", target, string.Empty, $"{data.Categories.Count} categories, {data.Families.Count} families, {types} types." };
        if (counted.Count > 0)
        {
            lines.Add($"Parameters: {string.Join(", ", counted)}, and {familyParameters} across the loaded families.");
        }

        lines.Add($"{data.Datum.Levels.Count} levels, {data.Datum.Grids.Count} grids.");
        lines.Add(string.Empty);
        lines.Add("Nothing in the model was changed.");
        return string.Join("\n", lines);
    }
}
