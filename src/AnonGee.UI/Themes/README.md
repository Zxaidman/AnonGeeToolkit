# AnonGee theme: Blockwork Soft

The look of every C# AnonGee window. Design page (light and dark, every control):
Blockwork Soft, tokens **1.2.1**.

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

1. **Readable text at Revit's density.** Body, labels, inputs and tables are Segoe UI 12 DIP
   (9 pt, the size of Revit's Properties palette); small and caption 11. Controls are 26
   DIP tall, compact controls 22, table rows 22, card padding 10. A window should read as
   part of Revit, not as a larger app beside it. Space Grotesk is for headings only; JetBrains Mono only for code and fixed-width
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
   opens; only long lists, tables and reading text (a guide, a log: `Tag="AllowScroll"`
   on its ScrollViewer) scroll. Split a crowded window with tabs or step chips and fold
   options into cards. Buttons use `MinWidth`, never a fixed `Width`.
7. **One of five window types.** See below. No window sets its own size.

## Window types

Every `ToolWindow` sets `Kind` on its XAML root and nothing else about its size: no
`Width`, `Height`, `Min*`, `Max*`, `SizeToContent` or `ResizeMode`. The type fixes the shape
and sizes the window as a share of the screen's usable width, between a minimum and a
maximum; if that is taller than 85 % of the screen the window shrinks, keeping its shape.
So a tool looks the same on a wide desktop and on a laptop. The table is
`AnonGee.UI.Windows.WindowKinds`.

| Kind | Use it for | Shape | Share of width | Min → max (DIP) | At 1920×1080 |
|---|---|---|---|---|---|
| `Confirm` | yes / no, messages, progress | 16:10 | 24 % | 400 → 520 wide | 461 × 288 |
| `Picker` | a list and a few buttons | 3:4 portrait | 26 % | 400 → 520 wide | 499 × 666 |
| `Panel` | one task with one list | 3:2 | 40 % | 640 → 900 wide | 768 × 512 |
| `Workspace` | options next to a table | 16:10 | 62 % | 900 → 1280 wide | 1190 × 744 |
| `Studio` | several areas at once | 16:10 | 75 % | 1100 → 1600 wide | 1414 × 884 |

`Confirm` is fixed; the others can be resized and maximised by the user.

`tests/AnonGee.UI.Tests` enforces this: every window names a kind and no size, and each is
laid out at its size on a 1920×1080 screen, where any page scrolling fails the build. It
is also laid out on a 1366×768 laptop; overflow there is reported, not failed. CI uploads
screenshots of every window (light, dark, laptop) and the report as the `ui-snapshots`
artifact of the Revit 2026 job: look at them before asking for a review.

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
