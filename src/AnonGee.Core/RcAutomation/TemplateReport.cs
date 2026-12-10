using System.Text;
using AnonGee.Core.Structural;

namespace AnonGee.Core.RcAutomation;

/// <summary>The model's own description, as read by the Extract Template inventory.</summary>
/// <param name="Title">Document title.</param>
/// <param name="Path">Document path, empty when unsaved.</param>
/// <param name="SurveyOffsetMm">What the Survey Point reads where the Project Base Point reads zero.</param>
/// <param name="SurveyNote">Why the offset could not be read.</param>
public sealed record TemplateModel(string Title, string Path, double? SurveyOffsetMm, string? SurveyNote);

/// <summary>A level.</summary>
/// <param name="Name">Its name.</param>
/// <param name="ElevationMm">Its elevation.</param>
public sealed record TemplateLevel(string Name, double? ElevationMm);

/// <summary>A grid.</summary>
/// <param name="Name">Its name.</param>
/// <param name="SegmentMm">Its line, or null when it is not straight.</param>
public sealed record TemplateGrid(string Name, Segment2? SegmentMm);

/// <summary>Levels and grids.</summary>
/// <param name="Levels">Every level.</param>
/// <param name="Grids">Every grid, sorted by name.</param>
public sealed record TemplateDatum(IReadOnlyList<TemplateLevel> Levels, IReadOnlyList<TemplateGrid> Grids);

/// <summary>A category in use.</summary>
/// <param name="Name">Category name.</param>
/// <param name="Types">Element types in it.</param>
/// <param name="Instances">Instances in it.</param>
public sealed record TemplateCategory(string Name, int Types, int Instances);

/// <summary>A type inside a family.</summary>
/// <param name="Name">Type name.</param>
/// <param name="Mark">Type mark.</param>
/// <param name="Parameters">Parameter name to shown value, in the type's order.</param>
public sealed record TemplateType(string Name, string Mark, IReadOnlyList<KeyValuePair<string, string>> Parameters);

/// <summary>A family (loadable or system) and its types.</summary>
/// <param name="Category">Category name.</param>
/// <param name="Family">Family name.</param>
/// <param name="Loadable">True for a loadable family.</param>
/// <param name="Types">Its types, sorted by name.</param>
public sealed record TemplateFamily(string Category, string Family, bool Loadable, IReadOnlyList<TemplateType> Types);

/// <summary>A project, shared or global parameter.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Kind">Its data type id.</param>
/// <param name="Categories">Bound categories.</param>
/// <param name="Instance">Instance (true) or type binding.</param>
/// <param name="Shared">True when a shared parameter.</param>
/// <param name="SharedGuid">The shared parameter's GUID, if any.</param>
public sealed record BoundParameter(string Name, string Kind, IReadOnlyList<string> Categories, bool Instance, bool Shared, string SharedGuid);

/// <summary>A parameter seen on a family type.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Kind">Its data type id.</param>
/// <param name="Shared">True when a shared parameter.</param>
/// <param name="ReadOnly">True when it cannot be written.</param>
public sealed record FamilyParameter(string Name, string Kind, bool Shared, bool ReadOnly);

/// <summary>The parameters of one family.</summary>
/// <param name="Family">Family name.</param>
/// <param name="Parameters">Its parameters, sorted by name.</param>
public sealed record FamilyParameterSet(string Family, IReadOnlyList<FamilyParameter> Parameters);

/// <summary>Every parameter, by where it comes from.</summary>
/// <param name="Shared">Bound shared parameters.</param>
/// <param name="Project">Bound project parameters.</param>
/// <param name="Global">Global parameters.</param>
/// <param name="Family">Family parameters, per family.</param>
public sealed record TemplateParameters(IReadOnlyList<BoundParameter> Shared, IReadOnlyList<BoundParameter> Project, IReadOnlyList<BoundParameter> Global, IReadOnlyList<FamilyParameterSet> Family);

/// <summary>A sheet.</summary>
/// <param name="Number">Sheet number.</param>
/// <param name="Name">Sheet name.</param>
public sealed record TemplateSheet(string Number, string Name);

/// <summary>The drawing half.</summary>
/// <param name="Templates">View template names.</param>
/// <param name="Sheets">Sheets, sorted by number.</param>
/// <param name="TitleBlocks">Title blocks in use, "Family : Type".</param>
public sealed record TemplateViews(IReadOnlyList<string> Templates, IReadOnlyList<TemplateSheet> Sheets, IReadOnlyList<string> TitleBlocks);

/// <summary>
/// Everything a model contains, as plain data. A section that could not be read carries its
/// error text instead, so one failing section does not lose the others.
/// </summary>
public sealed record TemplateData
{
    /// <summary>The model.</summary>
    public TemplateModel Model { get; init; } = new("This model", string.Empty, null, null);

    /// <summary>Levels and grids.</summary>
    public TemplateDatum Datum { get; init; } = new([], []);

    /// <summary>Categories in use, sorted by name.</summary>
    public IReadOnlyList<TemplateCategory> Categories { get; init; } = [];

    /// <summary>Why categories could not be read.</summary>
    public string? CategoriesError { get; init; }

    /// <summary>Families and types.</summary>
    public IReadOnlyList<TemplateFamily> Families { get; init; } = [];

    /// <summary>Why families could not be read.</summary>
    public string? FamiliesError { get; init; }

    /// <summary>Parameters by scope.</summary>
    public TemplateParameters Parameters { get; init; } = new([], [], [], []);

    /// <summary>Views, sheets and title blocks.</summary>
    public TemplateViews Views { get; init; } = new([], [], []);
}

/// <summary>
/// Turns what a model contains into Markdown somebody can read and diff. Pure. Written for a
/// person and a diff at once: everything sorted, no timestamp, so re-extracting an unchanged
/// model produces an identical file. Ported from <c>rc_automation/template_report.py</c>.
/// </summary>
public static class TemplateReport
{
    private static readonly string[] SizeNames = ["b", "h", "Width", "Depth", "Thickness", "Length", "Diameter", "Default Thickness"];

    /// <summary>The whole report, ending in one newline.</summary>
    public static string Render(TemplateData? data)
    {
        data ??= new TemplateData();
        var lines = new List<string>();
        Model(lines, data.Model);
        Datum(lines, data.Datum);
        Categories(lines, data);
        Families(lines, data);
        Parameters(lines, data.Parameters);
        Views(lines, data.Views);
        lines.Add("---");
        lines.Add(string.Empty);
        lines.Add("_Written by AnonGee **Extract Template**. Read-only — nothing in the model was changed. Re-running it on an unchanged model produces an identical file, so this is worth committing and diffing._");
        return string.Join("\n", lines).TrimEnd() + "\n";
    }

    /// <summary><c>autodesk.spec.aec:length-2.0.0</c> shortened to <c>length</c>.</summary>
    public static string ShortKind(string? kind)
    {
        var text = kind ?? string.Empty;
        if (text.Contains(':', StringComparison.Ordinal))
        {
            text = text.Split(':')[^1];
        }

        if (text.Contains('-', StringComparison.Ordinal))
        {
            text = text.Split('-')[0];
        }

        return text.Length > 0 ? text : "—";
    }

    private static string Number(double? value) => value is null ? "—" : ScheduleText.G(value.Value);

    private static void Model(List<string> lines, TemplateModel model)
    {
        lines.Add($"# {(string.IsNullOrEmpty(model.Title) ? "This model" : model.Title)}");
        lines.Add(string.Empty);
        lines.Add("What this model contains, written out so it can be read, diffed and argued with outside Revit.");
        lines.Add(string.Empty);
        lines.Add("A `.rvt` is a compound binary that only Revit opens, so a template cannot be reviewed anywhere else. This is the model describing itself instead.");
        lines.Add(string.Empty);
        if (!string.IsNullOrEmpty(model.Path))
        {
            lines.Add($"- **File** — `{model.Path}`");
        }

        if (model.SurveyOffsetMm is { } offset)
        {
            lines.Add($"- **Survey offset** — {ScheduleText.G(offset)} mm. What the Survey Point reads where the Project Base Point reads zero.");
        }
        else if (!string.IsNullOrEmpty(model.SurveyNote))
        {
            lines.Add($"- **Survey offset** — not readable: {model.SurveyNote}");
        }

        lines.Add(string.Empty);
    }

    private static void Datum(List<string> lines, TemplateDatum datum)
    {
        if (datum.Levels.Count == 0 && datum.Grids.Count == 0)
        {
            return;
        }

        lines.Add("## Datum");
        lines.Add(string.Empty);
        lines.Add("What `levels.sync` and `grids.sync` match against. A name here is what the workbook has to write to reach this level — they are matched exactly, never fuzzily.");
        lines.Add(string.Empty);
        if (datum.Levels.Count > 0)
        {
            lines.Add("### Levels");
            lines.Add(string.Empty);
            lines.Add("| Name | Elevation (mm) |");
            lines.Add("| --- | ---: |");
            foreach (var level in datum.Levels.OrderBy(l => l.ElevationMm ?? 0))
            {
                lines.Add($"| `{level.Name}` | {Number(level.ElevationMm)} |");
            }

            lines.Add(string.Empty);
        }

        if (datum.Grids.Count > 0)
        {
            lines.Add("### Grids");
            lines.Add(string.Empty);
            lines.Add("| Name | From | To |");
            lines.Add("| --- | --- | --- |");
            foreach (var grid in datum.Grids)
            {
                string start;
                string end;
                if (grid.SegmentMm is { } s)
                {
                    start = $"{Number(s.Start.X)}, {Number(s.Start.Y)}";
                    end = $"{Number(s.End.X)}, {Number(s.End.Y)}";
                }
                else
                {
                    start = end = "not a straight line";
                }

                lines.Add($"| `{grid.Name}` | {start} | {end} |");
            }

            lines.Add(string.Empty);
        }
    }

    private static void Categories(List<string> lines, TemplateData data)
    {
        if (data.Categories.Count == 0 && data.CategoriesError is null)
        {
            return;
        }

        lines.Add("## Categories");
        lines.Add(string.Empty);
        lines.Add("What the model is made of. **Types** is what a template carries; **instances** is what a project has built with them — a template with types and no instances is doing its job.");
        lines.Add(string.Empty);
        lines.Add("| Category | Types | Instances |");
        lines.Add("| --- | ---: | ---: |");
        if (data.CategoriesError is not null)
        {
            lines.Add($"| _could not be read: {data.CategoriesError}_ | | |");
        }

        foreach (var row in data.Categories)
        {
            lines.Add($"| {row.Name} | {row.Types} | {row.Instances} |");
        }

        lines.Add(string.Empty);
    }

    private static void Families(List<string> lines, TemplateData data)
    {
        if (data.Families.Count == 0 && data.FamiliesError is null)
        {
            return;
        }

        lines.Add("## Families and types");
        lines.Add(string.Empty);
        lines.Add("Every family in the model and every type inside it. A **type mark** in bold is what a workbook's `TypeMark` column has to say to reach that type.");
        lines.Add(string.Empty);
        if (data.FamiliesError is not null)
        {
            lines.Add($"_Families could not be read: {data.FamiliesError}_");
            lines.Add(string.Empty);
        }

        foreach (var group in data.Families.GroupBy(f => string.IsNullOrEmpty(f.Category) ? "(none)" : f.Category).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            lines.Add($"### {group.Key}");
            lines.Add(string.Empty);
            foreach (var family in group.OrderBy(f => f.Family, StringComparer.Ordinal))
            {
                lines.Add($"- **{(string.IsNullOrEmpty(family.Family) ? "(unnamed)" : family.Family)}** _({(family.Loadable ? "loadable" : "system")})_");
                foreach (var type in family.Types)
                {
                    var sizes = Sizes(type.Parameters);
                    var line = new StringBuilder($"  - `{type.Name}`");
                    if (type.Mark.Length > 0)
                    {
                        line.Append(System.Globalization.CultureInfo.InvariantCulture, $" — **{type.Mark}**");
                    }

                    if (sizes.Length > 0)
                    {
                        line.Append(System.Globalization.CultureInfo.InvariantCulture, $" — {sizes}");
                    }

                    lines.Add(line.ToString());
                }
            }

            lines.Add(string.Empty);
        }
    }

    private static string Sizes(IReadOnlyList<KeyValuePair<string, string>> parameters)
    {
        var found = new List<string>();
        foreach (var name in SizeNames)
        {
            var value = parameters.LastOrDefault(p => p.Key == name).Value;
            if (!string.IsNullOrEmpty(value))
            {
                found.Add($"{name} {value}");
            }
        }

        return string.Join(", ", found.Take(4));
    }

    private static void Parameters(List<string> lines, TemplateParameters parameters)
    {
        if (parameters.Shared.Count + parameters.Project.Count + parameters.Global.Count + parameters.Family.Count == 0)
        {
            return;
        }

        lines.Add("## Parameters");
        lines.Add(string.Empty);
        lines.Add("**The section the workbook needs most.** Where a parameter comes from decides whether a value written into it survives: a shared parameter can be scheduled and tagged and lives through a family reload; a family parameter cannot leave its family; a project parameter exists only in this file. A workbook that writes to the wrong kind produces a value that quietly disappears.");
        lines.Add(string.Empty);
        Bound(lines, "Shared", "Scheduleable, taggable, and survives a family reload. **This is what a workbook should write to.**", parameters.Shared);
        Bound(lines, "Project", "Bound in this file only. A value written here does not travel to another model.", parameters.Project);
        Bound(lines, "Global", "One value for the whole project, not per element.", parameters.Global);
        if (parameters.Family.Count == 0)
        {
            return;
        }

        lines.Add("### Family");
        lines.Add(string.Empty);
        lines.Add("Belongs to the family and cannot be reached from outside it.");
        lines.Add(string.Empty);
        foreach (var family in parameters.Family)
        {
            var writable = family.Parameters.Count(p => !p.ReadOnly);
            lines.Add($"<details><summary><strong>{family.Family}</strong> — {family.Parameters.Count} parameters, {writable} writable</summary>");
            lines.Add(string.Empty);
            lines.Add("| Name | Type | Shared | Writable |");
            lines.Add("| --- | --- | --- | --- |");
            foreach (var row in family.Parameters)
            {
                lines.Add($"| `{row.Name}` | {ShortKind(row.Kind)} | {(row.Shared ? "yes" : "no")} | {(row.ReadOnly ? "no" : "yes")} |");
            }

            lines.Add(string.Empty);
            lines.Add("</details>");
            lines.Add(string.Empty);
        }
    }

    private static void Bound(List<string> lines, string title, string note, IReadOnlyList<BoundParameter> rows)
    {
        if (rows.Count == 0)
        {
            return;
        }

        lines.Add($"### {title}");
        lines.Add(string.Empty);
        lines.Add(note);
        lines.Add(string.Empty);
        lines.Add("| Name | Type | Per | Categories |");
        lines.Add("| --- | --- | --- | --- |");
        foreach (var row in rows)
        {
            var categories = row.Categories.Count > 0 ? string.Join(", ", row.Categories) : "—";
            lines.Add($"| `{row.Name}` | {ShortKind(row.Kind)} | {(row.Instance ? "instance" : "type")} | {categories} |");
        }

        lines.Add(string.Empty);
    }

    private static void Views(List<string> lines, TemplateViews views)
    {
        if (views.Templates.Count == 0 && views.Sheets.Count == 0 && views.TitleBlocks.Count == 0)
        {
            return;
        }

        lines.Add("## Views, sheets and title blocks");
        lines.Add(string.Empty);
        lines.Add("What `views.sync` and `sheets.sync` will have to work with.");
        lines.Add(string.Empty);
        if (views.Templates.Count > 0)
        {
            lines.Add($"**View templates** — {string.Join(", ", views.Templates.Select(n => $"`{n}`"))}");
            lines.Add(string.Empty);
        }

        if (views.TitleBlocks.Count > 0)
        {
            lines.Add($"**Title blocks** — {string.Join(", ", views.TitleBlocks.Select(n => $"`{n}`"))}");
            lines.Add(string.Empty);
        }

        if (views.Sheets.Count > 0)
        {
            lines.Add($"**Sheets** — {views.Sheets.Count}");
            lines.Add(string.Empty);
            lines.Add("| Number | Name |");
            lines.Add("| --- | --- |");
            foreach (var sheet in views.Sheets)
            {
                lines.Add($"| {sheet.Number} | {sheet.Name} |");
            }

            lines.Add(string.Empty);
        }
    }
}
