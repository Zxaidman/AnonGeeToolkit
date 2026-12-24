# AnonGee theme

One look for every C# AnonGee window, tokens **3.2.0** (Akshad, 2026-12-22: one design for
all controls, in the style of the cad2bim dialog). Tools use these styles and set no colours,
sizes or templates of their own.

> Simple purpose, simple architecture, simple design, simple implementation. Cut taglines,
> helper text and secondary labels. If a screen needs them to make sense, fix the layout.

## Which style for what

| You need | Use |
|---|---|
| The one action that changes the model | `ButtonPrimary` (filled red, last in the footer) |
| Any other action | `ButtonSecondary` (`ButtonNeutral` is the same) |
| Delete or remove | `ButtonDanger` |
| Close, Cancel, a row action | `ButtonGhost` |
| Choose one / several of a few options | `TagRadio` / `TagToggle` chips |
| Text box, combo box, check box, radio, list, table, tabs, progress | no style: they are themed by default |
| Window title, section title, card title; one key figure | `TextH1`, `TextH2`, `TextH3`; `TextFigure` |
| Body text; the name of a field; a dimmed note or count | `TextBody`; `TextLabel`; `TextCaption` (`TextSmall` is the same) |
| Code, error | `TextCode`, `TextError` |
| A card; one that folds; one with a fixed title | `CardBorder`, `CardExpander`, `GroupBox` |
| A line between two groups | `SectionDivider` |
| A type or count; a state | `Tag`, `TagAccent`; `TagSuccess`, `TagWarning`, `TagDanger` |
| The tick column of a table | `ctl:CheckColumn` (never a hand-made one) |
| A column of numbers | `themes:ThemedColumns.IsNumber="True"` on the column (right-aligned) |
| Something to know before going on | `Note`, `NoteSuccess`, `NoteWarning`, `NoteDanger` |
| What just happened | `ToolFrame.Status` (footer) |
| The parts of a window, in order | `ToolStep` |

`ControlGallery` in `tests/AnonGee.UI.Tests` draws all of them in every state; CI uploads the
pictures as `_Controls.*.png` in the `ui-snapshots` artifact.

## Files

| File | What it holds | Edit by hand? |
|---|---|---|
| `Theme.xaml` | Merges everything below. Windows get it through `ToolWindow`. | yes |
| `ThemePart.cs` | Merges one theme file and swaps the palette. Every file merges the parts it uses (siblings can't see each other in Revit). | yes |
| `AnonGeeTheme.cs` | The palette in use (light or dark). | yes |
| `Colors.Light.xaml`, `Colors.Dark.xaml` | Every colour and brush, same keys in both. | **no**, generated |
| `Metrics.xaml` | Radii, borders, control and row heights, spacing. | yes |
| `Typography.xaml` | Segoe UI (and Consolas for code), the `Text*` styles. | yes |
| `Controls.xaml` | Buttons, chips, inputs, check boxes, lists, scroll bars, window buttons. | yes |
| `Panels.xaml` | Cards, group boxes, dividers, tags, notes. | yes |
| `Data.xaml`, `ThemedColumns.cs` | Tables, tabs, progress bars. | yes |
| `Frame.xaml` | `ToolFrame` (title bar, footer) and `ToolStep`. | yes |

## The look in one screen

* **One font.** Segoe UI 12 DIP (9 pt, as Revit); window title 15, section title 14.
  Consolas for code only.
* **Three text levels.** Bold titles (`TextH*`, card and table headers), normal text (values,
  names of fields), dimmed notes (counts, results). Nothing in between.
* **Bands and lines.** A card or table starts with a header band over a line. Tables have a
  line under every row and between columns; tick lists have one under every row.
* **Tables never cut a column.** `ThemedColumns` gives every column a real minimum width, and
  what does not fit scrolls sideways. Use `Auto` for numbers and states, a star for text.
* **Two heights.** Controls and rows are at least 28 DIP. Radius 5 on controls, 6 on cards.
* **Three shapes.** A button is a grey block, an input is white with an edge, a chip is
  round. Nobody has to guess which is which. Three line weights: `Line.Default` (cards, tables),
  `Line.Input` (inputs), `Line.Strong` (check boxes, which are only an outline).
* **Three colours with a job.** Red fills the one main action. Blue marks what is selected
  and where the keyboard is. Status colours are for tags, notes and errors.
* **Two layers.** The window body is the grey canvas; what the user works in (cards, lists,
  tables, inputs) is white on it. The title bar is the charcoal of the cad2bim rail.
* **One rhythm.** 16 around the body and between columns, 8 between cards and controls. A
  card brings its own 8 below, so never add a margin above it.
* **One footer order.** Other actions, then Close, then the red main action, always last.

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
8. **States are fills, not outlines** (2026-12-22). Hover, pressed and selected change the
   fill only. Inputs have one outer border in every state: blue when focused, red on an
   error. Everything else shows keyboard focus as an even blue ring, never after a click.
9. **Never fix a height.** Controls and rows have a minimum height and grow with their text.
   One-line text ends in an ellipsis, never mid-letter.
10. **Numbered steps show where to start** (2026-12-12). A window with more than one part
    wraps each part in `ToolStep` (`Number`, a short verb-first `Header` such as "Pick
    sheets"), in reading order: left to right, top to bottom. A step that can't be used yet
    is `IsEnabled="False"` (greyed); `IsDone` turns its number green. The one red button
    comes last and names its result ("Renumber 12 sheets"), never "Apply" or "OK".
11. **One button per job, one name per job** (2026-12-23). The same job has the same name in
    every window: **Use Revit selection** (Revit's selection into the list, or a pick when
    nothing is selected), **Show in Revit** (the list's rows into Revit's selection), **Read
    again** (read the model again). Never two buttons for one job, and never a separate
    button to start a check that can run by itself.
12. **Windows remember choices** (2026-12-23). A tool's options come back the next time it
    opens: Bulk tools through `WriteChoices` / `ReadChoices` (saved with `ToolChoices`),
    other view models through `IRemembersChoices`, which `ToolWindow` calls on close. No
    "Save settings" buttons. A ghost **Reset** first in the footer puts them back to the start.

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

`AG.Color.*` / `AG.Brush.*` are the colours (`AG.Brush.Bg.Surface`, `AG.Brush.Text.Primary`).
Always use the brushes with `DynamicResource`; a test fails on `StaticResource`. Token versions
follow semver: renaming or removing a key is **major**, adding one is **minor**, changing a
value is **patch**. Bump `TOKENS_VERSION` in the generator and `AnonGeeTheme.TokensVersion`
together (the test checks they agree).

## Light and dark

The user chooses Follow Revit, Light or Dark in **AnonGee Settings** on the ribbon.
`Appearance/AppearanceService` keeps that choice (`Appearance.json` in the settings folder),
combines it with Revit's own theme, and is the only code that sets `AnonGeeTheme.Variant`.

Changing the variant swaps the one shared palette dictionary, so every open window and the
Filter Views pane recolour at once. Code that draws with brushes itself
holds one as a dependency property with `AffectsRender` (see `LevelStackView`). Ribbon icons always follow Revit, because they sit
on Revit's ribbon.
