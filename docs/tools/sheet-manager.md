# Sheet Manager

Labs › **Sheet Manager** (C# add-in, Revit 2025–2027). One modeless window, two tabs. Every
run is one transaction, so one Ctrl+Z undoes it.

## Sheets from Excel

1. **Export sheets...** writes this model's sheets to a workbook (worksheet `Sheets`). Or open
   your own `.xlsx` / `.xlsm`; Excel itself is not needed.
2. Edit or add rows in Excel, save, and click **Read again** (or **Open...**).
3. The preview shows what each row does. **Apply** runs every *Create* and *Update* row.

### Columns

| Column | Required | Accepted headers | Meaning |
|---|---|---|---|
| Sheet Number | yes | Number, Sheet No, No, Drawing Number | Matches a row to a sheet. Numbers are never changed. |
| Sheet Name | yes | Name, Sheet Title, Title, Drawing Name | Blank keeps the current name. |
| Title Block | no | Titleblock, Title Block Type, Border | `Family : Type`, a type name only one family has, or a family with one type. Blank on a new row uses the window's default. |
| Views | no | View, View Names, Placed Views, Viewports | Views, legends and schedules to place, separated by `;` or line breaks. Write `Floor Plan: Level 1` when two views share a name. |
| *anything else* | no | | A sheet or title-block parameter (Drawn By, Checked By, Issue Date, ...). Blank cells leave the value as it is. |

Header matching ignores case, spaces, `_`, `.` and `-`. The header row may sit below a title
(the first 20 rows are searched). Cells are read as text; numbers with units such as
`1200 mm` are set through Revit's own unit parsing.

### What each row does

| Action | When |
|---|---|
| Create | The number is new. |
| Update | The sheet exists and its name, title block, a value or its views differ. |
| Unchanged | The sheet already matches. |
| Skip | The sheet exists and *Update sheets that already exist* is off. |
| Error | No number, a number repeated in the workbook, or an unknown title block on a new row. |

Problems with one view or one value are shown in the row and the rest of the row still applies:
an unknown parameter column, a view already on another sheet (it is not moved), a view two rows
ask for (it goes to the first), or a value Revit refuses (read-only, wrong type, reported after
Apply).

### Placing views

New views are placed inside the title block with a 15 mm margin, in rows in the order listed,
10 mm apart, each row centred. Views already on the sheet are not touched. When they do not
fit, they are laid out from the top and the sheet is named in the report.

## Align viewports

Pick the reference sheet and viewport (the largest is preselected). Every other sheet with a
viewport of the same view type is listed and ticked; on each sheet the one with the same scale,
then the largest, moves.

| Line up by | Use |
|---|---|
| Model origin | Plans of the same scale: grids and levels sit at the same place on every sheet. |
| Centre / Top left / Bottom left | Any viewport, by its box. |

Legends, drafting views and 3D views have no model origin; choose a box anchor for those.

## For developers

* Pure logic: `src/AnonGee.Core/Sheets` (planner, export format, layout, alignment) and
  `src/AnonGee.Core/Tables/HeaderedTable.cs`, tested in `tests/AnonGee.Core.Tests`.
* Revit helpers: `src/AnonGee.Revit/Sheets`.
* Tool: `src/AnonGee.Features.Documentation/SheetManager`; view-model tests in
  `tests/AnonGee.Features.Documentation.Tests` (Windows).
