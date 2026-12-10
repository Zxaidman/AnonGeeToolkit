using System.Globalization;
using AnonGee.Core.ParameterSync;

namespace AnonGee.Core.Tests.ParameterSync;

/// <summary>A small model: two walls of one type and a door, with instance and type parameters.</summary>
internal static class SyncTestData
{
    public static readonly SyncColumn Comments = new("Comments", false, SyncValueKind.Text, false);
    public static readonly SyncColumn Width = new("Width", true, SyncValueKind.Number, false, "mm", "autodesk.unit.unit:millimeters-1.0.1");
    public static readonly SyncColumn Fire = new("Fire Rated", false, SyncValueKind.YesNo, false);
    public static readonly SyncColumn Area = new("Area", false, SyncValueKind.Number, true, "m²", "autodesk.unit.unit:squareMeters-1.0.1");

    public static readonly IReadOnlyList<SyncColumn> Columns = [Comments, Width, Fire, Area];

    public static SyncTable Table(string comments1 = "North", double width = 200, string fire1 = "No") =>
        new(new SyncSource(SyncSourceKind.Category, -2000011, "Walls"), "Tower A", Columns,
        [
            Row("uid-1", 101, comments1, width, fire1, 12.5),
            Row("uid-2", 102, "South", width, "Yes", 8.0),
        ]);

    public static SyncRow Row(string uid, long id, string comments, double width, string fire, double area) =>
        new(uid, id, "Walls", "Basic Wall: Generic 200", 900, [Cell(comments), Cell(width), Cell(fire), new SyncCell(area, SyncCellState.ReadOnly)]);

    public static SyncCell Cell(object? value) => new(value, SyncCellState.Editable);

    /// <summary>What WorkbookReader would give back for the written sheets: every cell as invariant text.</summary>
    public static Dictionary<string, IReadOnlyList<IReadOnlyList<string>>> AsRead(IReadOnlyList<SyncSheet> sheets) =>
        sheets.ToDictionary(
            s => s.Name,
            s => (IReadOnlyList<IReadOnlyList<string>>)new[] { s.Headers.ToList() }
                .Concat(s.Rows.Select(r => r.Select(v => SyncValues.Format(v)).ToList()))
                .Select(r => (IReadOnlyList<string>)r)
                .ToList(),
            StringComparer.OrdinalIgnoreCase);

    /// <summary>Sets one cell of the data sheet (row 1-based in Excel terms, column by header).</summary>
    public static void Edit(Dictionary<string, IReadOnlyList<IReadOnlyList<string>>> book, int excelRow, string header, string value)
    {
        var data = book["Walls"];
        var column = data[0].ToList().IndexOf(header);
        var row = data[excelRow - 1].ToList();
        row[column] = value;
        var rows = data.ToList();
        rows[excelRow - 1] = row;
        book["Walls"] = rows;
    }

    public static string Num(double v) => v.ToString("R", CultureInfo.InvariantCulture);
}
