using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AnonGee.UI.Themes;
using AnonGee.UI.Windows;

namespace AnonGee.UI.Tests;

/// <summary>
/// The window-type rule (Themes/README.md, "Window types"): every ToolWindow names a
/// <see cref="WindowKind"/>, sets no size of its own, and its content fits that size
/// without page scrolling. Snapshots of every window go to ANONGEE_UI_SNAPSHOTS when set.
/// </summary>
public partial class WindowKindTests
{
    private static readonly string[] SizeAttributes =
        ["Width", "Height", "MinWidth", "MinHeight", "MaxWidth", "MaxHeight", "SizeToContent", "ResizeMode"];

    public static TheoryData<string> Windows()
    {
        var data = new TheoryData<string>();
        foreach (var file in RepoFiles.ToolXaml().Where(IsToolWindow))
        {
            data.Add(file);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Windows))]
    public void Names_a_kind_and_no_size_of_its_own(string file)
    {
        var root = RootTag(file);
        Assert.Matches(KindAttribute(), root);
        foreach (var attribute in SizeAttributes)
        {
            Assert.DoesNotMatch(new Regex($@"\s{attribute}=""", RegexOptions.CultureInvariant), root);
        }
    }

    [Fact]
    public void Sizes_keep_their_ratio_and_fit_small_screens()
    {
        foreach (var kind in Enum.GetValues<WindowKind>().Where(k => k != WindowKind.Unset))
        {
            var spec = WindowKinds.Spec(kind);
            foreach (var screen in new[] { Offscreen.Desktop, Offscreen.Laptop, new Size(3440, 1400), new Size(1280, 680) })
            {
                var size = WindowKinds.SizeFor(kind, screen);
                Assert.InRange(size.Width / size.Height, spec.Ratio * 0.99, spec.Ratio * 1.01);
                Assert.True(size.Height <= (screen.Height * WindowKinds.MaxHeightShare) + 1, $"{kind} too tall on {screen}");
                Assert.True(size.Width <= spec.MaxWidth + 1, $"{kind} wider than its maximum on {screen}");
            }
        }
    }

    /// <summary>Content fits its window type without page scrolling: only lists and tables scroll.</summary>
    [Theory]
    [MemberData(nameof(Windows))]
    public void Content_fits_without_page_scrolling(string file)
    {
        var problems = new List<string>();
        foreach (var (screen, name) in new[] { (Offscreen.Desktop, "desktop"), (Offscreen.Laptop, "laptop") })
        {
            Sta.Run(() =>
            {
                AnonGeeTheme.Variant = ThemeVariant.Light;
                Offscreen.Show(XamlFile.Load(file), screen, window =>
                {
                    var size = WindowKinds.SizeFor(((ToolWindow)window).Kind, screen);
                    problems.AddRange(PageOverflows(window).ToList().Select(p => $"{name} {size.Width}x{size.Height}: {p}"));
                    Snapshot(window, file, name);
                });
            });
        }

        Report(file, problems);

        // Required on the reference desktop. On a 1366x768 laptop a window keeps its shape but
        // shrinks, so the densest tools may scroll there; those are reported, not failed.
        var onDesktop = problems.Where(p => p.StartsWith("desktop", StringComparison.Ordinal)).ToList();
        Assert.True(onDesktop.Count == 0, string.Join(Environment.NewLine, onDesktop));
    }

    /// <summary>Dark snapshots, for eyes only.</summary>
    [Theory]
    [MemberData(nameof(Windows))]
    public void Renders_in_the_dark_palette(string file) => Sta.Run(() =>
    {
        AnonGeeTheme.Variant = ThemeVariant.Dark;
        Offscreen.Show(XamlFile.Load(file), Offscreen.Desktop, window => Snapshot(window, file, "dark"));
    });

    // A "page" scroll viewer is one a window put around content; the ones inside lists,
    // tables, combo boxes and text boxes are expected to scroll and are ignored.
    private static IEnumerable<string> PageOverflows(Window window)
    {
        foreach (var viewer in Descendants<ScrollViewer>(window))
        {
            // Tag="AllowScroll" marks reading text (a guide, a log) that may scroll.
            if (viewer.TemplatedParent is ItemsControl or TextBoxBase || !viewer.IsVisible || Equals(viewer.Tag, "AllowScroll"))
            {
                continue;
            }

            if (viewer.ExtentHeight > viewer.ViewportHeight + 1 || viewer.ExtentWidth > viewer.ViewportWidth + 1)
            {
                yield return $"{Describe(viewer)} scrolls ({viewer.ExtentWidth:0}x{viewer.ExtentHeight:0} in {viewer.ViewportWidth:0}x{viewer.ViewportHeight:0})";
            }
        }

        // Clipped without a scroll bar: an element got less height than it asked for in the
        // real layout pass. Inside a scroll viewer that is the viewer's business (above).
        // Start at the frame: on a CI screen smaller than the window, the window itself is cut.
        if (window.Content is DependencyObject frame)
        {
            foreach (var clipped in Clipped(frame))
            {
                yield return clipped;
            }
        }
    }

    private static IEnumerable<string> Clipped(DependencyObject root)
    {
        var stack = new Stack<DependencyObject>([root]);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (current is ScrollViewer || current is FrameworkElement { IsVisible: false })
            {
                continue;
            }

            // A stretched Shape (chevrons, icons) reports its geometry's size as ActualHeight,
            // which is smaller than the box it asked for without anything being cut.
            if (current is FrameworkElement element && element != root && element is not System.Windows.Shapes.Shape)
            {
                var asked = element.DesiredSize.Height - element.Margin.Top - element.Margin.Bottom;
                if (asked > element.ActualHeight + 1 && element.ActualHeight > 0)
                {
                    yield return $"{Describe(element)} clipped ({asked:0} asked, {element.ActualHeight:0} given)";
                    continue; // its children are clipped with it; report the outermost only
                }
            }

            for (var i = VisualTreeHelper.GetChildrenCount(current) - 1; i >= 0; i--)
            {
                stack.Push(VisualTreeHelper.GetChild(current, i));
            }
        }
    }

    private static string Describe(FrameworkElement element)
    {
        var names = new List<string>();
        for (DependencyObject? current = element; current is not null && names.Count < 4; current = VisualTreeHelper.GetParent(current))
        {
            if (current is FrameworkElement { Name.Length: > 0 } named)
            {
                names.Add(named.Name);
            }
        }

        return names.Count > 0 ? string.Join(" < ", names) : element.GetType().Name;
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root)
        where T : DependencyObject
    {
        var stack = new Stack<DependencyObject>([root]);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (current is T match)
            {
                yield return match;
            }

            for (var i = VisualTreeHelper.GetChildrenCount(current) - 1; i >= 0; i--)
            {
                stack.Push(VisualTreeHelper.GetChild(current, i));
            }
        }
    }

    private static string? SnapshotDir => Environment.GetEnvironmentVariable("ANONGEE_UI_SNAPSHOTS") is { Length: > 0 } dir ? dir : null;

    private static void Snapshot(Window window, string file, string suffix)
    {
        if (SnapshotDir is not { } dir || window.Content is not FrameworkElement content)
        {
            return;
        }

        Directory.CreateDirectory(dir);
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(content.ActualWidth), (int)Math.Ceiling(content.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(content);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(Path.Combine(dir, $"{Path.GetFileNameWithoutExtension(file)}.{suffix}.png"));
        encoder.Save(stream);
    }

    private static void Report(string file, List<string> problems)
    {
        if (SnapshotDir is not { } dir)
        {
            return;
        }

        Directory.CreateDirectory(dir);
        File.AppendAllLines(Path.Combine(dir, "fit-report.txt"),
            problems.Count == 0 ? [$"OK   {file}"] : problems.Select(p => $"FAIL {file}: {p}"));
    }

    private static bool IsToolWindow(string file) => RootTag(file).StartsWith("<win:ToolWindow", StringComparison.Ordinal);

    private static string RootTag(string file)
    {
        var text = File.ReadAllText(Path.Combine(RepoFiles.Root, file));
        var start = text.IndexOf("<win:ToolWindow", StringComparison.Ordinal);
        if (start < 0)
        {
            return string.Empty;
        }

        return text[start..(text.IndexOf('>', start) + 1)];
    }

    [GeneratedRegex(@"\sKind=""(Confirm|Picker|Panel|Workspace|Studio)""", RegexOptions.CultureInvariant)]
    private static partial Regex KindAttribute();
}
