using AnonGee.App.Ribbon.Features;

namespace AnonGee.App.Ribbon;

/// <summary>
/// Where every AnonGee button sits. Buttons are defined per feature project in
/// <c>Ribbon/Features/*Ribbon.cs</c>; this file only places them.
/// </summary>
/// <remarks>
/// <para>
/// Panels run left to right in the order the work usually happens (agreed with Akshad,
/// 2026-12-10): set up and generate the model, edit the structure, control what views show,
/// document, and finally Labs, which keeps tools still in development apart from the rest. The add-in's own settings and version come last.
/// Moving a tool out of Labs is a one-line move between panels.
/// </para>
/// <para>
/// Related tools share a split button (the face runs the last one used) or a pulldown, which
/// keeps the tab narrow. Revit stacks only two or three items; one item becomes a large button.
/// cad2bim, CAD QA and CAD2BIM Audit stay on their own pyRevit tab.
/// </para>
/// </remarks>
internal static class RibbonLayout
{
    /// <summary>"AnonGee Beta" while the pyRevit "AnonGee" tab exists; "AnonGee" from 4.0.0.</summary>
    public const string TabName = "AnonGee Beta";

    public static IReadOnlyList<PanelEntry> Panels { get; } =
    [
        new PanelEntry("Model",
        [
            AutoLevelRibbon.AutoLevel,
            ModelingRibbon.GenerateModel,
        ]),
        new PanelEntry("Structure",
        [
            StructuralRibbon.DrawFloor,
            StructuralRibbon.ConvertFloor,
            StructuralRibbon.ConvertColumn,
            RebarRibbon.RebarVisibility,
            new StackEntry([EssentialsRibbon.RotateColumn, StructuralRibbon.RoundElementDist, EssentialsRibbon.Joins]),
        ]),
        new PanelEntry("Views",
        [
            EssentialsRibbon.LinkManager,
        ]),
        new PanelEntry("Document",
        [
            new StackEntry([AnnotationRibbon.TagAnnotate, EssentialsRibbon.ExportSchedule]),
            BulkRibbon.Bulk,
        ]),
        new PanelEntry("Labs",
        [
            FiltersRibbon.FilterViewManager,
            new StackEntry([ModelingRibbon.RcAutomation, RebarRibbon.BbsGenerator, ModelingRibbon.ExtractTemplate]),
            ModelingRibbon.ExcelBridge,
            DocumentationRibbon.SheetManager,
            DataRibbon.ParameterSync,
            ViewsRibbon.SectionBox,
            ModelHealthRibbon.ModelHealth,
        ]),
        new PanelEntry("Add-in",
        [
            new StackEntry([SettingsRibbon.Settings, SettingsRibbon.About]),
        ]),
    ];
}
