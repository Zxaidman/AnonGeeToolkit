using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using AnonGee.UI.Controls;
using AnonGee.UI.Status;
using AnonGee.UI.Themes;

namespace AnonGee.UI.Tests;

/// <summary>
/// One sheet with every shared control in every state, for people to look at: the picture that
/// shows whether the design holds together. It uses the same styles as the tools.
/// </summary>
internal static class ControlGallery
{
    private static readonly string[] DropDownItems = ["Plan views"];

    private enum State
    {
        Normal,
        Hover,
        Pressed,
        Focused,
        Disabled,
    }

    /// <summary>Two columns: controls by state on the left, containers and data on the right.</summary>
    public static FrameworkElement Build(ResourceDictionary theme)
    {
        var root = new Grid
        {
            Resources = theme, Width = 1240, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
        };
        root.SetResourceReference(Panel.BackgroundProperty, "AG.Brush.Bg.Canvas");
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(660) });
        root.ColumnDefinitions.Add(new ColumnDefinition());
        var left = new StackPanel { Margin = new Thickness(20) };
        var right = new StackPanel { Margin = new Thickness(0, 20, 20, 20) };
        Grid.SetColumn(right, 1);
        root.Children.Add(left);
        root.Children.Add(right);
        Controls(left);
        Containers(right);
        return root;
    }

    private static void Controls(Panel panel)
    {
        Title(panel, "Buttons");
        panel.Children.Add(StateRow("", s => Text(s.ToString(), "TextSmall")));
        foreach (var (name, style) in new[] { ("Main action", "ButtonPrimary"), ("Secondary", "ButtonSecondary"), ("Danger", "ButtonDanger"), ("Quiet", "ButtonGhost") })
        {
            panel.Children.Add(StateRow(name, _ => Styled(new Button { Content = name }, style)));
        }

        Title(panel, "Chips");
        panel.Children.Add(StateRow("Off", _ => Styled(new RadioButton { Content = "Floors" }, "TagRadio")));
        panel.Children.Add(StateRow("Chosen", _ => Styled(new RadioButton { Content = "Floors", IsChecked = true, GroupName = Guid.NewGuid().ToString() }, "TagRadio")));

        Title(panel, "Inputs");
        panel.Children.Add(StateRow("Text", _ => new TextBox { Text = "Level 1" }));
        panel.Children.Add(StateRow("Drop-down", _ => new ComboBox { ItemsSource = DropDownItems, SelectedIndex = 0 }));
        panel.Children.Add(StateRow("Check", _ => new CheckBox { Content = "Walls" }));
        panel.Children.Add(StateRow("Checked", _ => new CheckBox { Content = "Walls", IsChecked = true }));
        panel.Children.Add(StateRow("Radio", _ => new RadioButton { Content = "All" }));
        panel.Children.Add(StateRow("Radio on", _ => new RadioButton { Content = "All", IsChecked = true, GroupName = Guid.NewGuid().ToString() }));

        Title(panel, "List rows");
        panel.Children.Add(StateRow("Row", _ => Styled(new ListBoxItem { Content = "A-101 Plan" }, "ListBoxItemBase")));
        panel.Children.Add(StateRow("Selected", _ => Styled(new ListBoxItem { Content = "A-101 Plan", IsSelected = true }, "ListBoxItemBase")));

        Title(panel, "Text");
        panel.Children.Add(Text("Window title", "TextH1"));
        panel.Children.Add(Text("Section title", "TextH2"));
        panel.Children.Add(Text("Card title", "TextH3"));
        panel.Children.Add(Text("Body text for what the user reads.", "TextBody"));
        panel.Children.Add(Text("Name of a field", "TextLabel"));
        panel.Children.Add(Text("Secondary text for labels and counts", "TextSmall"));

        Title(panel, "Steps");
        var steps = new UniformGrid { Columns = 3 };
        steps.Children.Add(new ToolStep { Number = 1, Header = "Pick sheets", IsDone = true, Content = Text("Done", "TextSmall") });
        steps.Children.Add(new ToolStep { Number = 2, Header = "Set numbers", Content = Text("Now", "TextSmall") });
        steps.Children.Add(new ToolStep { Number = 3, Header = "Check", IsEnabled = false, Content = Text("Later", "TextSmall") });
        panel.Children.Add(steps);
    }

    private static void Containers(Panel panel)
    {
        Title(panel, "Card, divider, tags");
        var card = new StackPanel();
        card.Children.Add(Text("Card title", "TextH3"));
        card.Children.Add(Text("A plain card groups what belongs together.", "TextBody"));
        card.Children.Add(Styled(new Rectangle(), "SectionDivider"));
        var tags = new WrapPanel();
        tags.Children.Add(Styled(new ContentControl { Content = "Structural Plan" }, "Tag"));
        tags.Children.Add(Styled(new ContentControl { Content = "12 selected" }, "TagAccent"));
        tags.Children.Add(Styled(new ContentControl { Content = "Good" }, "TagSuccess"));
        tags.Children.Add(Styled(new ContentControl { Content = "Watch" }, "TagWarning"));
        tags.Children.Add(Styled(new ContentControl { Content = "Conflict" }, "TagDanger"));
        card.Children.Add(tags);
        panel.Children.Add(Styled(new Border { Child = card, Margin = new Thickness(0, 0, 0, 8) }, "CardBorder"));
        panel.Children.Add(new Expander { Header = "Source", Tag = "3 views", Content = Text("A card that folds away.", "TextBody") });
        panel.Children.Add(new Expander { Header = "Options", Tag = "Metric", IsExpanded = false });
        panel.Children.Add(new GroupBox { Header = "Group", Content = Text("A card with a fixed title.", "TextBody") });

        Title(panel, "Notes");
        foreach (var (style, text) in new[]
                 {
                     ("Note", "12 views use this template."), ("NoteSuccess", "All sheets were renumbered."),
                     ("NoteWarning", "3 views are locked and will be skipped."), ("NoteDanger", "Two sheets would get the same number."),
                 })
        {
            panel.Children.Add(Styled(new ContentControl { Content = text, Margin = new Thickness(0, 0, 0, 6) }, style));
        }

        Title(panel, "Table");
        panel.Children.Add(Table());

        Title(panel, "Tabs, progress, status");
        var tabs = new TabControl { Height = 74 };
        tabs.Items.Add(new TabItem { Header = "Warnings", Content = Text("The selected tab has a blue underline.", "TextBody") });
        tabs.Items.Add(new TabItem { Header = "Families" });
        tabs.Items.Add(new TabItem { Header = "CAD files" });
        panel.Children.Add(tabs);
        panel.Children.Add(new ProgressBar { Value = 60, Margin = new Thickness(0, 0, 0, 12) });
        var badges = new WrapPanel();
        foreach (var message in new[] { StatusMessage.Info("12 sheets"), StatusMessage.Success("Saved"), StatusMessage.Error("Could not save") })
        {
            badges.Children.Add(new StatusBadge { Message = message, Margin = new Thickness(0, 0, 8, 0) });
        }

        panel.Children.Add(badges);
    }

    private sealed record Sheet(string Number, string Name, int Views, bool Print);

    private static DataGrid Table()
    {
        var grid = new DataGrid { AutoGenerateColumns = false, CanUserAddRows = false };
        grid.Columns.Add(new DataGridTextColumn { Header = "Number", Binding = new System.Windows.Data.Binding(nameof(Sheet.Number)) });
        grid.Columns.Add(new DataGridTextColumn { Header = "Name", Binding = new System.Windows.Data.Binding(nameof(Sheet.Name)), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        var views = new DataGridTextColumn { Header = "Views", Binding = new System.Windows.Data.Binding(nameof(Sheet.Views)) };
        ThemedColumns.SetIsNumber(views, true);
        grid.Columns.Add(views);
        grid.Columns.Add(new DataGridCheckBoxColumn { Header = "Print", Binding = new System.Windows.Data.Binding(nameof(Sheet.Print)) { Mode = System.Windows.Data.BindingMode.OneWay } });
        grid.ItemsSource = new[]
        {
            new Sheet("A-101", "Ground floor plan", 2, true), new Sheet("A-102", "First floor plan", 1, true),
            new Sheet("S-201", "Reinforcement of the retaining wall along the northern boundary", 4, false),
        };
        grid.SelectedIndex = 1;
        return grid;
    }

    private static void Title(Panel panel, string text)
    {
        var title = Text(text, "TextH2");
        title.Margin = new Thickness(0, panel.Children.Count == 0 ? 0 : 16, 0, 8);
        panel.Children.Add(title);
    }

    private static TextBlock Text(string text, string style) => Styled(new TextBlock { Text = text }, style);

    private static T Styled<T>(T element, string style)
        where T : FrameworkElement
    {
        element.SetResourceReference(FrameworkElement.StyleProperty, style);
        return element;
    }

    // One control in five states, in equal columns after a label.
    private static Grid StateRow(string label, Func<State, FrameworkElement> create)
    {
        var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });
        var name = Text(label, "TextSmall");
        name.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(name);
        foreach (var state in Enum.GetValues<State>())
        {
            row.ColumnDefinitions.Add(new ColumnDefinition());
            var cell = new Grid { Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
            var control = create(state);
            cell.Children.Add(control);
            Force(control, state, cell);
            Grid.SetColumn(cell, (int)state + 1);
            row.Children.Add(cell);
        }

        return row;
    }

    // WPF offers no public way to fake the pointer or keyboard focus, so set the read-only
    // properties the styles' triggers watch.
    private static void Force(FrameworkElement control, State state, Grid cell)
    {
        switch (state)
        {
            case State.Hover:
                Set(control, typeof(UIElement), "IsMouseOverPropertyKey");
                break;
            case State.Pressed:
                Set(control, typeof(UIElement), "IsMouseOverPropertyKey");
                if (control is ButtonBase)
                {
                    Set(control, typeof(ButtonBase), "IsPressedPropertyKey");
                }

                break;
            case State.Focused:
                Set(control, typeof(UIElement), "IsKeyboardFocusWithinPropertyKey");
                control.Loaded += (_, _) =>
                {
                    if (control.FocusVisualStyle is { } ring)
                    {
                        cell.Children.Add(new Control { Style = ring, IsHitTestVisible = false, Focusable = false });
                    }
                };
                break;
            case State.Disabled:
                control.IsEnabled = false;
                break;
            default:
                break;
        }
    }

    private static void Set(FrameworkElement control, Type owner, string keyField)
    {
        var field = owner.GetField(keyField, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
            ?? throw new InvalidOperationException($"{owner.Name}.{keyField} not found in this WPF version.");
        control.SetValue((DependencyPropertyKey)field.GetValue(null)!, true);
    }
}
