namespace AnonGee.App.Ribbon;

/// <summary>Anything that can sit on a ribbon panel.</summary>
internal abstract record RibbonEntry;

/// <summary>A push button that runs one command.</summary>
/// <param name="Key">Unique id; also the icon folder name, for example "BulkDelete.LineStyles".</param>
/// <param name="Text">Label under or beside the icon. Use "\n" to break a large button's label.</param>
/// <param name="Command">The <c>IExternalCommand</c> type.</param>
/// <param name="ToolTip">First line of the tooltip.</param>
/// <param name="LongDescription">Shown when the user keeps hovering: how to use it, what to watch for.</param>
/// <param name="IconAssembly">Assembly holding the icons, by name.</param>
internal sealed record ButtonEntry(
    string Key, string Text, Type Command, string ToolTip, string LongDescription, string IconAssembly) : RibbonEntry;

/// <summary>A drop-down of push buttons.</summary>
internal sealed record PulldownEntry(
    string Key, string Text, string ToolTip, string IconAssembly, IReadOnlyList<ButtonEntry> Buttons) : RibbonEntry;

/// <summary>A split button: its face runs the last-used child; the arrow lists them all.</summary>
internal sealed record SplitEntry(
    string Key, string Text, string IconAssembly, IReadOnlyList<ButtonEntry> Buttons) : RibbonEntry;

/// <summary>Two or three small items stacked vertically. One item is shown as a normal large button.</summary>
internal sealed record StackEntry(IReadOnlyList<RibbonEntry> Items) : RibbonEntry;

/// <summary>A ribbon panel.</summary>
internal sealed record PanelEntry(string Name, IReadOnlyList<RibbonEntry> Items);
