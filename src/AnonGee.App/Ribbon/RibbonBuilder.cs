using AnonGee.Core.Diagnostics;
using AnonGee.UI.Imaging;
using Autodesk.Revit.UI;

namespace AnonGee.App.Ribbon;

/// <summary>
/// Turns <see cref="RibbonLayout"/> into Revit ribbon controls, and swaps icons when
/// the user changes Revit's light/dark theme.
/// </summary>
internal sealed class RibbonBuilder
{
    private readonly UIControlledApplication _application;
    private readonly List<(RibbonButton Button, string Key, string Assembly)> _iconTargets = [];

    public RibbonBuilder(UIControlledApplication application) =>
        _application = application ?? throw new ArgumentNullException(nameof(application));

    /// <summary>Creates the tab and every panel.</summary>
    public void Build(string tabName, IEnumerable<PanelEntry> panels)
    {
        try
        {
            _application.CreateRibbonTab(tabName);
        }
        catch (Autodesk.Revit.Exceptions.ArgumentException)
        {
            // The tab already exists (another AnonGee build or a reload): add to it.
        }

        foreach (var panelEntry in panels)
        {
            var panel = _application.CreateRibbonPanel(tabName, panelEntry.Name);
            foreach (var entry in panelEntry.Items)
            {
                Add(panel, entry);
            }
        }

        ApplyIcons();
        FileLog.Info($"Ribbon built: {_iconTargets.Count} buttons on '{tabName}'");
    }

    /// <summary>Re-applies every icon for the current Revit theme.</summary>
    public void ApplyIcons()
    {
        var dark = UIThemeManager.CurrentTheme == UITheme.Dark;
        foreach (var (button, key, assembly) in _iconTargets)
        {
            button.Image = IconLoader.Load(assembly, key, 16, dark);
            button.LargeImage = IconLoader.Load(assembly, key, 32, dark);
        }
    }

    private void Add(RibbonPanel panel, RibbonEntry entry)
    {
        switch (entry)
        {
            case StackEntry { Items.Count: 1 } single:
                Add(panel, single.Items[0]);
                break;

            case StackEntry { Items.Count: 2 or 3 } stack:
                var data = stack.Items.Select(ToData).ToList();
                var created = data.Count == 2
                    ? panel.AddStackedItems(data[0], data[1])
                    : panel.AddStackedItems(data[0], data[1], data[2]);
                for (var i = 0; i < created.Count; i++)
                {
                    Register(created[i], stack.Items[i]);
                }

                break;

            case StackEntry stack:
                throw new InvalidOperationException($"A ribbon stack holds 1 to 3 items, not {stack.Items.Count}.");

            default:
                Register(panel.AddItem(ToData(entry)), entry);
                break;
        }
    }

    private static RibbonItemData ToData(RibbonEntry entry) => entry switch
    {
        ButtonEntry button => ToButtonData(button),
        SplitEntry split => new SplitButtonData(split.Key, split.Text),
        PulldownEntry pulldown => new PulldownButtonData(pulldown.Key, pulldown.Text) { ToolTip = pulldown.ToolTip },
        _ => throw new InvalidOperationException($"{entry.GetType().Name} cannot be placed here."),
    };

    private static PushButtonData ToButtonData(ButtonEntry button) =>
        new(button.Key, button.Text, button.Command.Assembly.Location, button.Command.FullName)
        {
            ToolTip = button.ToolTip,
            LongDescription = button.LongDescription,
        };

    private void Register(RibbonItem item, RibbonEntry entry)
    {
        switch (item, entry)
        {
            case (SplitButton split, SplitEntry definition):
                _iconTargets.Add((split, definition.IconKey ?? definition.Key, definition.IconAssembly));
                foreach (var child in definition.Buttons)
                {
                    var button = split.AddPushButton(ToButtonData(child));
                    _iconTargets.Add((button, child.Key, child.IconAssembly));
                }

                split.IsSynchronizedWithCurrentItem = true;
                break;

            case (PulldownButton pulldown, PulldownEntry definition):
                _iconTargets.Add((pulldown, definition.IconKey ?? definition.Key, definition.IconAssembly));
                foreach (var child in definition.Buttons)
                {
                    var button = pulldown.AddPushButton(ToButtonData(child));
                    _iconTargets.Add((button, child.Key, child.IconAssembly));
                }

                break;

            case (PushButton button, ButtonEntry definition):
                _iconTargets.Add((button, definition.Key, definition.IconAssembly));
                break;
        }
    }
}
