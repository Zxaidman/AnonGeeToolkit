# AnonGee theme: Plain

The look of every C# AnonGee window, tokens **2.0.0**. Plain replaced Blockwork Soft in
3.1.0 (Akshad, 2026-12-11: "keep simple like DiRoots.One", one size and one colour scheme
across every window).

> Simple purpose, simple architecture, simple design, simple implementation. Cut taglines,
> helper text and secondary labels. If a screen needs them to make sense, fix the layout.

## Files

| File | What it holds | Edit by hand? |
|---|---|---|
| `Theme.xaml` | Merges everything below, in order. Windows get it through `ToolWindow`. | yes |
| `ThemePart.cs` | Merges one theme file, cached per variant. Every file merges the parts it uses (siblings can't see each other in Revit). | yes |
| `AnonGeeTheme.cs` | `AnonGeeTheme.Variant` (Light / Dark). | yes |
| `Colors.Light.xaml`, `Colors.Dark.xaml` | Every colour and brush, same keys in both. | **no**, generated |
| `Metrics.xaml` | Radii, border width, control and row heights, spacing. | yes |
| `Typography.xaml` | Segoe UI (and Consolas for code), the `Text*` styles. | yes |
| `Controls.xaml` | Buttons, inputs, check boxes, lists, cards, scroll bars, implicit defaults, `CardExpander`, `Tag` / `TagAccent` / `TagToggle` / `TagRadio`, caption buttons, `*OnDark` pane controls. | yes |
| `Panels.xaml` | `SectionGroup`, `SectionDivider`. | yes |
| `Data.xaml` | Implicit `DataGrid`, `TabControl`, `ProgressBar` styles. | yes |
| `Frame.xaml` | The `ToolFrame` every tool window uses: title bar (min / max / close), footer. | yes |
| `Icons.xaml` | Icon geometry. | yes |

## The look in one screen

* **One font, one size.** Segoe UI 12 DIP (9 pt, Revit's Properties palette) for
  everything; window title 14, section title 13, card titles 12 SemiBold. Hierarchy is
  weight and colour, never another typeface. Consolas for code only.
* **One border.** 1 DIP, radius 3 on controls and 4 on containers. No shadows.
* **Three colours with a job.** Red fills the one main action of a window
  (`ButtonPrimary`). Blue marks what is selected or checked (`AG.Brush.Select.*`: rows,
  tabs, check boxes, chips) and keyboard focus (`AG.Brush.Focus.Ring`). Red text and
  borders mean an error. Everything else is neutral grey.
* **Plain title bar.** The window's own surface with the tool name and the window
  buttons; no coloured band, no Windows chrome.
* **Dark** is Revit's blue-grey, softer contrast; **light** is white and grey.

## Standing UI rules (Akshad)

These apply to every window, now and later. The shared layer enforces what it can.

1. **No taglines, helper text or secondary labels.** A window shows its name, its inputs
   and its actions. `ToolFrame.Subtitle` is for live context only (a count, the active
   model), never a description of the tool. If a control needs a sentence to be
   understood, change the control or the layout; a `ToolTip` is the last resort.
2. **One tool per task.** Before adding a window, check no other tool already does it.
3. **No system colours.** Every control is themed; never set colours in tool XAML.
4. **No Windows chrome.** Every window derives from `ToolWindow` and wraps its content
   in `ToolFrame`.
5. **Cards and tags.** Group a form into collapsible cards (`CardExpander`, a short
   summary in `Tag`). Show states, types and counts as tags; choose among a few options
   with `TagRadio` / `TagToggle` chips rather than a drop-down.
6. **No scrolling at default size.** Every button and input is visible when the window
   opens; only long lists, tables and reading text (`Tag="AllowScroll"` on its
   ScrollViewer) scroll. Buttons use `MinWidth`, never a fixed `Width`.
7. **One of five window types.** See below. No window sets its own size.
8. **Inputs have one outer border** in every state; focus is blue, an error red, and a
   button's keyboard focus is an even 2 DIP ring with a 2 DIP gap.
9. **Numbered steps show where to start** (2026-12-12). A window with more than one part
   wraps each part in `ToolStep` (`Number`, a short verb-first `Header` such as "Pick
   sheets"), in reading order: left to right, top to bottom. A step that can't be used yet
   is `IsEnabled="False"` (greyed); `IsDone` turns its number green. The one red button
   comes last and names its result ("Renumber 12 sheets"), never "Apply" or "OK".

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
| `Picker` | a list and a few buttons | 3:4 portrait | 20 % | 360 → 440 wide | 384 × 512 |
| `Panel` | one task with one list | 3:2 | 32 % | 560 → 760 wide | 614 × 410 |
| `Workspace` | a list next to the steps | 3:2 | 40 % | 720 → 900 wide | 768 × 512 |
| `Studio` | several areas at once | 16:10 | 55 % | 960 → 1280 wide | 1056 × 660 |

`Confirm` is fixed; the others can be resized and maximised by the user, and reopen at
the size and place they were last closed (`WindowPlacement`, per window class, only if
still on a screen). Sizes were cut on 2026-12-12 so the model stays visible beside a tool.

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
* `*OnDark` keys are for the Revit dockable pane (Filter View Manager). They match Revit's
  own panel grey and are the same in both variants.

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

