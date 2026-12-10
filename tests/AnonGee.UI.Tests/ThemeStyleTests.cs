using System.IO.Packaging;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using AnonGee.UI.Themes;

namespace AnonGee.UI.Tests;

/// <summary>Every style in the theme resolves its resources and can be applied, in both palettes.</summary>
public class ThemeStyleTests
{
    static ThemeStyleTests() => _ = PackUriHelper.UriSchemePack; // registers pack://

    /// <summary>Styles for parts that only live inside a parent control; the parent's test covers them.</summary>
    private static readonly HashSet<Type> HostedParts =
    [
        typeof(ToolTip), typeof(ContextMenu), typeof(DataGridRow), typeof(DataGridCell),
        typeof(DataGridColumnHeader), typeof(DataGridRowHeader), typeof(DataGridColumnHeadersPresenter),
    ];

    public static TheoryData<ThemeVariant> Variants() => [ThemeVariant.Light, ThemeVariant.Dark];

    [Theory]
    [MemberData(nameof(Variants))]
    public void Every_part_loads_on_its_own(ThemeVariant variant) => Sta.Run(() =>
    {
        AnonGeeTheme.Variant = variant;
        foreach (var part in ThemePart.Parts)
        {
            Assert.NotEmpty(AllResources(ThemePart.Load(part)));
        }
    });

    [Theory]
    [MemberData(nameof(Variants))]
    public void No_style_has_an_unresolved_value(ThemeVariant variant) => Sta.Run(() =>
    {
        AnonGeeTheme.Variant = variant;
        var problems = new List<string>();
        foreach (var (key, value) in AllResources(ThemePart.Load("Theme")))
        {
            if (value == DependencyProperty.UnsetValue)
            {
                problems.Add($"{key}: UnsetValue");
            }
            else if (value is Style style)
            {
                problems.AddRange(UnsetSetters(style).Select(p => $"{key}: {p}"));
            }
        }

        Assert.Empty(problems);
    });

    [Theory]
    [MemberData(nameof(Variants))]
    public void Every_style_applies_to_a_live_control(ThemeVariant variant) => Sta.Run(() =>
    {
        AnonGeeTheme.Variant = variant;
        var failures = new List<string>();
        foreach (var (key, value) in AllResources(ThemePart.Load("Theme")))
        {
            if (value is not Style { TargetType: { } type } style || !CanHost(type))
            {
                continue;
            }

            try
            {
                var control = (FrameworkElement)Activator.CreateInstance(type)!;
                control.Style = style;
                Fill(control);
                Offscreen.Show(control);
            }
            catch (Exception ex)
            {
                failures.Add($"{key} ({type.Name}): {ex.GetBaseException().Message}");
            }
        }

        Assert.Empty(failures);
    });

    public sealed record Row(string Name, int Count, bool Ticked);

    // Content that makes the templates' item, header and cell parts render too.
    private static void Fill(FrameworkElement control)
    {
        switch (control)
        {
            case DataGrid grid:
                grid.ItemsSource = new[] { new Row("Level 1", 1, true), new Row("Level 2", 2, false) };
                break;
            case TabControl tabs:
                tabs.Items.Add(new TabItem { Header = "One", Content = "First" });
                tabs.Items.Add(new TabItem { Header = "Two", Content = "Second" });
                break;
            case ItemsControl items:
                items.ItemsSource = new[] { "One", "Two" };
                break;
            case HeaderedContentControl headered:
                headered.Header = "Header";
                headered.Content = "Content";
                break;
            case ContentControl content:
                content.Content = "Content";
                break;
            case TextBox text:
                text.Text = "Text";
                break;
            case ProgressBar progress:
                progress.Value = 40;
                break;
            default:
                break;
        }
    }

    private static bool CanHost(Type type) =>
        typeof(FrameworkElement).IsAssignableFrom(type)
        && !type.IsAbstract
        && type.GetConstructor(Type.EmptyTypes) is not null
        && !HostedParts.Contains(type);

    private static IEnumerable<string> UnsetSetters(Style style)
    {
        for (var current = style; current is not null; current = current.BasedOn)
        {
            foreach (var setter in current.Setters.OfType<Setter>())
            {
                if (setter.Value == DependencyProperty.UnsetValue)
                {
                    yield return setter.Property.Name;
                }
            }

            foreach (var setter in current.Triggers.SelectMany(TriggerSetters))
            {
                if (setter.Value == DependencyProperty.UnsetValue)
                {
                    yield return "trigger " + setter.Property.Name;
                }
            }
        }
    }

    private static IEnumerable<Setter> TriggerSetters(TriggerBase trigger) => trigger switch
    {
        Trigger t => t.Setters.OfType<Setter>(),
        MultiTrigger m => m.Setters.OfType<Setter>(),
        DataTrigger d => d.Setters.OfType<Setter>(),
        MultiDataTrigger md => md.Setters.OfType<Setter>(),
        _ => [],
    };

    // Reading each value forces WPF's deferred load, which is where a bad reference throws.
    private static List<(object Key, object Value)> AllResources(ResourceDictionary dictionary)
    {
        var seen = new HashSet<ResourceDictionary>(ReferenceEqualityComparer.Instance);
        var result = new List<(object, object)>();
        Walk(dictionary);
        return result;

        void Walk(ResourceDictionary current)
        {
            if (!seen.Add(current))
            {
                return;
            }

            foreach (var merged in current.MergedDictionaries)
            {
                Walk(merged);
            }

            foreach (var key in current.Keys.Cast<object>().ToList())
            {
                result.Add((key, current[key]));
            }
        }
    }
}
