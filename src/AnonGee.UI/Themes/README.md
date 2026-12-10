# AnonGee theme: Blockwork Soft

The look of every C# AnonGee window. Design page (light and dark, every control):
Blockwork Soft, tokens **1.2.0**.

## Files

| File | What it holds | Edit by hand? |
|---|---|---|
| `Theme.xaml` | Merges everything below, in order. Windows get it through `ToolWindow`. | yes |
| `ThemePart.cs` | Merges one theme file, cached per variant. Every file merges the parts it uses (siblings can't see each other in Revit). | yes |
| `AnonGeeTheme.cs` | `AnonGeeTheme.Variant` (Light / Dark). | yes |
| `Colors.Light.xaml`, `Colors.Dark.xaml` | Every colour and brush, same keys in both. | **no**, generated |
| `Metrics.xaml` | Radii, border widths, control and row heights, spacing. | yes |
| `Typography.xaml` | Fonts (Segoe UI body, Space Grotesk headings, JetBrains Mono code) and the `Text*` styles. | yes |
| `Controls.xaml` | Buttons, inputs, check boxes, lists, cards, scroll bars, implicit defaults, `CardExpander`, `Tag` / `TagAccent` / `TagToggle`, caption buttons, `*OnDark` pane controls. | yes |
| `Panels.xaml` | Window and dialog templates, `SectionGroup`, `SectionDivider`. | yes |
| `Data.xaml` | Implicit `DataGrid`, `TabControl`, `ProgressBar` styles. | yes |
| `Frame.xaml` | The `ToolFrame` every tool window uses: header that is also the window title bar (min / max / close), footer. | yes |
| `Icons.xaml` | Icon geometry. | yes |
| `Fonts/` | Space Grotesk and JetBrains Mono (SIL OFL 1.1, see `OFL.txt`). | no |

## Standing UI rules (Akshad, 2026-12-10)

These apply to every window, now and later. The shared layer enforces what it can.

1. **Readable text.** Body, labels, inputs and tables are Segoe UI 13 (small and caption
   12). Space Grotesk is for headings only; JetBrains Mono only for code and fixed-width
   numbers, never for prose or badges. Nothing thinner than Normal weight.
2. **No system colours.** Every control is themed, so no black text on the dark palette.
   `Controls.xaml` gives CheckBox, RadioButton, TextBox, ComboBox, ListBox, Label, ToolTip
   and Expander implicit styles, so a control that names no style is still themed. Never
   set colours in tool XAML.
3. **Dark matches Revit.** The dark palette is Revit's blue-grey, not near-black, with
   softer contrast. Light stays as it is.
4. **No Windows chrome.** No white title bar or border. `ToolWindow` removes it
   (`WindowChrome`) and the `ToolFrame` header is the title bar, with our own minimise,
   maximise and close buttons. Every window derives from `ToolWindow` and wraps its content
   in `ToolFrame`.
5. **Cards and tags.** Group a form into collapsible cards (`CardExpander`, put a short
   summary in `Tag`). Show states, types and counts as tags (`Tag`, `TagAccent`); choose
   among a few options with `TagToggle` chips rather than a drop-down. Keep `SectionGroup`
   for a group that holds the window's main list or table.
6. **No scrolling at default size.** Every button and input is visible when the window
   opens. `ToolWindow` grows a window to fit its content on first load (up to 92 % of the
   screen) and keeps it centred. Buttons use `MinWidth`, never a fixed `Width`, so longer
   labels are never clipped. Only long lists and tables scroll.

## Changing a colour

All colours live in one table, `tools/theme/build_palette.py`. Change it there, then run

```
python tools/theme/build_palette.py
python -m unittest tests.test_theme_palette
```

The test fails if the generated XAML is stale, if Light and Dark stop having the same
keys, if a key is used before the dictionary that defines it is merged, if a tool names a
key that does not exist, or if a text or control colour drops below WCAG 2.1 AA.

## Keys

* `AG.Color.*` / `AG.Brush.*` are the semantic tokens (`AG.Brush.Bg.Surface`,
  `AG.Brush.Text.Primary`, `AG.Brush.Focus.Ring`, ...). New theme XAML uses these.
* The older names (`BrushPureWhite`, `BrushCharcoalBlack`, `ButtonPrimary`, `TextH3`, ...)
  are the theme contract that tool XAML is written against. They are kept and now carry
  the colour of their role: `BrushPureWhite` is the surface colour, so it is dark in the
  dark variant. Do not rename them.
* `*OnDark` keys are for Revit dockable panes. They match Revit's own panel grey and are
  the same in both variants.

Token versions follow semver: renaming or removing a key is **major**, adding a key is
**minor**, changing a value is **patch**. Bump `TOKENS_VERSION` in the generator and
`AnonGeeTheme.TokensVersion` together (the test checks they agree).

## Light and dark

`AnonGeeTheme.Variant` picks the palette. The App project sets it once at start-up from
Revit's theme, before the first window opens:

```csharp
AnonGeeTheme.Variant = UIThemeManager.CurrentTheme == UITheme.Dark
    ? ThemeVariant.Dark : ThemeVariant.Light;
```

The theme dictionary is parsed once and tools bind colours with `StaticResource`, so
switching Revit's theme while it runs takes effect after a restart.
`AnonGeeTheme.RestartRequired` tells a `ThemeChanged` handler when to say so.

## Design rules the templates enforce

* Inputs have one outer border in every state. No inner rectangle and no WPF validation
  adorner: an error turns the same border red.
* Focus is blue (`AG.Brush.Focus.Ring`) so it never looks like an error.
* Block buttons have a hard 2 DIP offset shadow drawn by a second `Border` (not an
  `Effect`, which would turn text greyscale). They press down 1 DIP.
* Keyboard focus on a button is an even 2 DIP ring with a 2 DIP gap that also hides the
  shadow. It is a `FocusVisualStyle`, so it shows for keyboard navigation only.
* Red is for the one main action (`ButtonPrimary`), the selected tab marker and the
  selected-row bar. Secondary actions are graphite outlines.
* Borders are 1.5 DIP. With layout rounding this draws 2 device pixels at 100-150 %
  display scaling.
