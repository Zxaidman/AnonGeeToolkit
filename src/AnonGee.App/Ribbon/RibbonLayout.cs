using AnonGee.App.Ribbon.Features;

namespace AnonGee.App.Ribbon;

/// <summary>
/// Where every AnonGee button sits: panels and stacks mirror the pyRevit tab so users
/// find tools where they always were. Buttons themselves are defined per feature project
/// in <c>Ribbon/Features/*Ribbon.cs</c>.
/// </summary>
/// <remarks>
/// Tooltip text is carried over from each pushbutton's bundle.yaml. Version lines
/// are dropped: the whole add-in has one version, shown in the log and installer.
/// cad2bim, CAD QA and CAD2BIM Audit stay on the pyRevit tab.
/// </remarks>
internal static class RibbonLayout
{
    /// <summary>
    /// Ribbon tab name. Separate from the pyRevit "AnonGee" tab while both exist, so
    /// it is always clear which engine ran a tool. Becomes "AnonGee" at 3.0.0.
    /// </summary>
    public const string TabName = "AnonGee Beta";

    public static IReadOnlyList<PanelEntry> Panels { get; } =
    [
        new PanelEntry("Essential",
        [
            new StackEntry([RebarRibbon.Rebar, EssentialsRibbon.BulkRename, EssentialsRibbon.BulkDelete]),
            new StackEntry([EssentialsRibbon.AutoDim, EssentialsRibbon.ExportSchedule, EssentialsRibbon.RotateColumn]),
            new StackEntry([EssentialsRibbon.JoinPriority, EssentialsRibbon.ToggleRevitLinks, EssentialsRibbon.UnjoinByCategory]),
            new StackEntry([StructuralRibbon.ConvertFloor, StructuralRibbon.DrawFloor, StructuralRibbon.RoundElementDist]),
            AutoLevelRibbon.AutoLevel,
        ]),
        new PanelEntry("Advance",
        [
            FiltersRibbon.FilterParameter,
            FiltersRibbon.ParameterCombine,
        ]),
        new PanelEntry("Core",
        [
            new StackEntry([ModelingRibbon.BimGeneration, ModelingRibbon.FramewinToBim]),
        ]),
        new PanelEntry("Dev",
        [
            new StackEntry([RebarRibbon.BbsGenerator, ModelingRibbon.ExtractTemplate]),
            new StackEntry([ModelingRibbon.BridgeCheck, ModelingRibbon.BridgeListener, ModelingRibbon.RcAutomation]),
            FiltersRibbon.FilterViewManager,
        ]),
    ];
}
