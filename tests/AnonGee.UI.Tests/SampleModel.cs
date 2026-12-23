using System.Dynamic;
using System.IO;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using AnonGee.UI.Status;

namespace AnonGee.UI.Tests;

/// <summary>
/// Stands in for the view model of any window. It reads the window's bindings from its XAML and
/// answers each one with a believable value: rows for a list, a long name for text, a number for
/// a number column, the first option for a choice. So every window can be drawn full, and a new
/// window is covered without writing data for it.
/// </summary>
internal sealed partial class SampleModel : DynamicObject
{
    private const int RowCount = 14;

    private static readonly string[] Names =
    [
        "01 GROUND FLOOR LVL.", "02 1ST FLOOR LVL.", "Structural Framing", "CH-Concrete-Rectangular-Column: CH-ST_COLUMN_RCC_160X1250",
        "Walls", "Reinforcement of the northern retaining wall", "A-101", "Doors",
    ];

    private static readonly string[] Words = ["In model", "Change", "Loaded", "Conflict"];
    private static readonly string[] Numbers = ["0", "3150", "11850.000", "1595", "+2900"];

    private readonly Dictionary<string, Kind> _kinds;
    private readonly Dictionary<string, object?> _values = new(StringComparer.Ordinal);
    private readonly int _row;

    private SampleModel(Dictionary<string, Kind> kinds, int row)
    {
        _kinds = kinds;
        _row = row;
    }

    private enum Shape
    {
        Text,
        Word,
        Number,
        Flag,
        List,
        First,
        Index,
        Model,
        Status,
        Choice,
        Nothing,
    }

    /// <summary>Data for one tool window, given its path in the repository.</summary>
    public static SampleModel For(string file)
    {
        var kinds = new Dictionary<string, Kind>(StringComparer.Ordinal);
        Read(kinds, file);

        // The shared controls inside the window have bindings of their own; the window's win.
        foreach (var shared in RepoFiles.ToolXaml().Where(f => f.StartsWith("src/AnonGee.UI/", StringComparison.Ordinal)))
        {
            Read(kinds, shared);
        }

        return new SampleModel(kinds, 0);
    }

    /// <inheritdoc/>
    public override bool TryGetMember(GetMemberBinder binder, out object? result)
    {
        ArgumentNullException.ThrowIfNull(binder);
        if (!_values.TryGetValue(binder.Name, out result))
        {
            result = _kinds.TryGetValue(binder.Name, out var kind) ? Create(binder.Name, kind) : null;
            _values[binder.Name] = result;
        }

        return true;
    }

    /// <inheritdoc/>
    public override bool TrySetMember(SetMemberBinder binder, object? value)
    {
        ArgumentNullException.ThrowIfNull(binder);
        _values[binder.Name] = value;
        return true;
    }

    /// <summary>What a drop-down without a DisplayMemberPath shows.</summary>
    public override string ToString() => Names[_row % Names.Length];

    private object? Create(string name, Kind kind) => kind.Shape switch
    {
        Shape.Text => Names[(_row + name.Length) % Names.Length],
        Shape.Word => Words[_row % Words.Length],
        Shape.Number => Numbers[(_row + name.Length) % Numbers.Length],
        Shape.Flag => kind.Value is null ? _row % 3 != 2 : kind.Value == "True",
        Shape.List => Rows(),
        Shape.First => _kinds.Where(k => k.Value.Shape == Shape.List && k.Value.Value == name).Select(k => First(k.Key)).FirstOrDefault(),
        Shape.Index => 0,
        Shape.Model => this,
        Shape.Status => StatusMessage.Success("18 levels read"),
        Shape.Choice => kind.Value,
        _ => null,
    };

    private SampleModel[] Rows() => [.. Enumerable.Range(0, RowCount).Select(i => new SampleModel(_kinds, i))];

    private SampleModel? First(string list)
    {
        if (!_values.TryGetValue(list, out var rows))
        {
            _values[list] = rows = Rows();
        }

        return (rows as SampleModel[])?[0];
    }

    private static void Read(Dictionary<string, Kind> kinds, string file)
    {
        var shownTogether = new HashSet<(XElement?, string?, string?)>();
        foreach (var element in XDocument.Load(Path.Combine(RepoFiles.Root, file)).Descendants())
        {
            foreach (var attribute in element.Attributes().Where(static a => !a.IsNamespaceDeclaration))
            {
                var binding = Binding().Match(attribute.Value);
                if (!binding.Success || ElsewhereBound().IsMatch(attribute.Value.Replace("ElementName=Root", string.Empty, StringComparison.Ordinal)))
                {
                    continue;
                }

                var path = binding.Groups["path"].Value.Split('.').Where(static p => p is not "DataContext").ToArray();
                foreach (var part in path.SkipLast(1))
                {
                    kinds.TryAdd(part, new Kind(Shape.Model));
                }

                if (path.Length > 0)
                {
                    // The same name can be bound twice: a tooltip says nothing about it, a list says most.
                    var kind = Classify(element, attribute, path[^1], shownTogether);
                    if (!kinds.TryGetValue(path[^1], out var known) || known.Shape == Shape.Nothing
                        || (kind.Shape == Shape.List && known.Shape == Shape.Text))
                    {
                        kinds[path[^1]] = kind;
                    }
                }
            }
        }
    }

    private static Kind Classify(XElement element, XAttribute attribute, string name, HashSet<(XElement?, string?, string?)> shownTogether)
    {
        var target = attribute.Name.LocalName;
        var option = Parameter().Match(attribute.Value) is { Success: true } match ? match.Groups["value"].Value : null;
        switch (target)
        {
            case "ItemsSource":
                // The drop-down's selected item must be one of its rows.
                var selected = Binding().Match(element.Attribute("SelectedItem")?.Value ?? string.Empty);
                return new Kind(Shape.List, selected.Success ? selected.Groups["path"].Value.Split('.')[^1] : null);
            case "SelectedItem":
                return new Kind(Shape.First);
            case "SelectedIndex":
                return new Kind(Shape.Index);
            case "DataContext":
                return new Kind(Shape.Model);
            case "Status" or "Message":
                return new Kind(Shape.Status);
            case "Command" or "CommandParameter" or "ToolTip":
                return new Kind(Shape.Nothing);
            case "IsBusy":
                return new Kind(Shape.Flag, "False");
            case "IsChecked" when option is not null:
                return new Kind(Shape.Choice, option);
            case "Visibility":
                // Panels that take turns in one place: show the first, not all of them on top of each other.
                var place = (element.Parent, element.Attribute("Grid.Row")?.Value, element.Attribute("Grid.Column")?.Value);
                var isFirst = shownTogether.Add(place);
                return new Kind(Shape.Flag, (option == "Invert") != isFirst ? "True" : "False");
            case "Checked":
                return new Kind(Shape.Flag);
            case "Binding" when element.Name.LocalName is "DataTrigger" or "Condition":
                return new Kind(Shape.Flag, "False");
            case "Binding" when element.Attributes().Any(static a => a.Name.LocalName.EndsWith("IsNumber", StringComparison.Ordinal)):
                return new Kind(Shape.Number);
            default:
                if (target.StartsWith("Is", StringComparison.Ordinal) || target.StartsWith("Can", StringComparison.Ordinal) || target == "Enabled")
                {
                    return new Kind(Shape.Flag, "True");
                }

                return new Kind(ShortWord().IsMatch(name) || element.Name.LocalName == "TextBox" ? Shape.Word : Shape.Text);
        }
    }

    [GeneratedRegex(@"^\{Binding\s+(?:Path=)?(?<path>[A-Za-z_][\w.]*)(?=[,}\s])", RegexOptions.CultureInvariant)]
    private static partial Regex Binding();

    [GeneratedRegex(@"RelativeSource=|ElementName=|Source=", RegexOptions.CultureInvariant)]
    private static partial Regex ElsewhereBound();

    [GeneratedRegex(@"ConverterParameter=(?<value>\w+)", RegexOptions.CultureInvariant)]
    private static partial Regex Parameter();

    [GeneratedRegex(@"State|Status|Kind|Severity|Action|Turn|Shape|Mark|Prefix|Suffix|Command|Detail|Count|Unit|Size|Source|Badge", RegexOptions.CultureInvariant)]
    private static partial Regex ShortWord();

    private sealed record Kind(Shape Shape, string? Value = null);
}
