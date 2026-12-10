# Parameter Sync with Excel

Ribbon: **AnonGee Beta › Labs › Parameter Sync**. Code: `src/AnonGee.Features.Data/ParameterSync`
(Revit access, window), `src/AnonGee.Core/ParameterSync` (layout and diff rules, tested on any OS).

## Workflow

1. **Export.** Pick a schedule (its parameter fields are ticked) or a category (your project
   and shared parameters plus Mark and Comments are ticked). Tick more parameters if needed and
   click *Export to Excel...*. The workbook opens.
2. **Edit** the white columns in Excel and save. Sort, filter, hide or delete rows freely.
3. **Import.** *Open workbook...* (or *Re-check* after saving again). The preview lists:

   | Tag | Meaning | Ticked by default |
   |---|---|---|
   | Change | Edited in Excel, unchanged in Revit since the export | yes |
   | Conflict | Edited in Excel **and** changed in Revit since the export | no (*Tick conflicts* to overwrite) |
   | Invalid | The value does not fit (text in a number, unknown element, type rows disagree) | cannot tick |
   | Read-only | Revit will not set this parameter | cannot tick |
   | No element / No parameter | The element was deleted, or lacks the parameter | cannot tick |

4. **Apply ticked.** One transaction, "AnonGee · Parameter Sync", one Ctrl+Z. The workbook is
   compared again afterwards, so the preview shows only what is still different.

## Workbook format (version 1)

| Sheet | Visible | Content |
|---|---|---|
| *source name* | yes | `UniqueId`, `ElementId`, `Category`, `Family and Type` (grey, reference), then one column per parameter |
| `AnonGee Sync` | hidden | Format version, model, source, export time, and per column: parameter, type/instance, value type, read-only, unit |
| `AnonGee Baseline` | hidden | Every value as exported, as text |

Headers read `Name`, `Name (Type)` for a type parameter, and `Name [unit]` for a measured value.

* **Matching.** Rows match by `UniqueId`. A hand-made sheet without it can use `ElementId`, but
  ids are only meaningful in the model they came from, so UniqueId is never replaced by the id.
* **Numbers** are real Excel numbers in the unit named in the header (the project unit at
  export). If the project's units change later, the workbook's unit is still honoured.
* **Yes/No** accepts Yes, No, TRUE, FALSE, 1, 0. **Element values** read `[311] Level 1`; keep the
  `[id]`. An empty element cell clears the value; an empty number cell is refused (type 0).
* **Type parameters** change every element of the type, so they are written once per type;
  rows of one type that ask for different values are refused.
* **Three-way compare.** With the baseline, a cell equal to the baseline was not edited and the
  model's value is kept even if Revit changed it. Without it (hand-made sheet), every
  difference from the model is an edit.
* **Same-name parameters.** Parameters are looked up by name (`LookupParameter`); when a model
  has two with one name, Revit returns the first.

A newer format version is refused with a message instead of being guessed at.
