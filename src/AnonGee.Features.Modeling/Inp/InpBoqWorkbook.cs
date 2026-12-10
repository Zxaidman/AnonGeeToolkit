using System.Globalization;
using AnonGee.Core.Inp;
using AnonGee.Excel;

namespace AnonGee.Features.Modeling.Inp;

/// <summary>
/// FramewinToBIM's bill of quantities and material take-off, as a workbook: Columns, Beams,
/// Slabs, Summary and BOQ sheets.
/// </summary>
/// <remarks>
/// Ported from the BOQ post-process of FramewinToBIM's <c>script.py</c>. <b>Deliberate change:</b>
/// written with the add-in's own .xlsx writer instead of driving Excel through COM (with a CSV
/// fallback when Excel was missing), so it works without Excel installed and never leaves an
/// invisible Excel process behind. The BOQ amounts stay formulas (<c>=D*E</c>, <c>=SUM</c>), so
/// a rate changed in Excel flows through.
/// </remarks>
public static class InpBoqWorkbook
{
    private const string TitleFill = "1F3A5A";
    private const string HeadFill = "0063B1";
    private const string TotalFill = "DDE5E8";
    private const string White = "FFFFFF";
    private const string Rupees = "₹#,##0.00";

    private static readonly CellStyle Title = new() { Bold = true, FontSize = 13, FontColor = White, Fill = TitleFill, Align = CellAlign.Center };
    private static readonly CellStyle Head = new() { Bold = true, FontColor = White, Fill = HeadFill, Align = CellAlign.Center, Border = CellBorder.Thin };
    private static readonly CellStyle Body = new() { Border = CellBorder.Thin };
    private static readonly CellStyle Total = new() { Bold = true, Fill = TotalFill, Border = CellBorder.Thin };

    /// <summary>The five sheets.</summary>
    public static IReadOnlyList<StyledSheet> Build(IReadOnlyList<TakeOffItem> items, string sourceFile, DateTime when)
    {
        ArgumentNullException.ThrowIfNull(items);
        var columns = items.Where(i => i.Kind == TakeOffKind.Column).ToList();
        var beams = items.Where(i => i.Kind == TakeOffKind.Beam).ToList();
        var slabs = items.Where(i => i.Kind == TakeOffKind.Slab).ToList();
        return
        [
            Sections("Columns", "COLUMN SCHEDULE  -  Concrete Take-Off", columns),
            Sections("Beams", "BEAM SCHEDULE  -  Concrete Take-Off", beams),
            Slabs(slabs),
            Summary(items, sourceFile, when),
            Bill(items),
        ];
    }

    /// <summary>Where the workbook goes: beside the .inp file, else the temp folder.</summary>
    public static string PathFor(string inpPath, DateTime when)
    {
        var folder = System.IO.Path.GetDirectoryName(inpPath);
        if (string.IsNullOrEmpty(folder) || !System.IO.Directory.Exists(folder))
        {
            folder = System.IO.Path.GetTempPath();
        }

        return System.IO.Path.Combine(folder, InpQuantities.FileName(inpPath, when));
    }

    private static StyledSheet Sections(string name, string title, IReadOnlyList<TakeOffItem> items)
    {
        string[] headers = ["#", "Mark", "Level", "Type", "Material", "b (mm)", "h (mm)", "Length (m)", "Concrete (m³)", "Formwork (m²)"];
        var sheet = Table(name, title, headers);
        var row = 3;
        foreach (var (item, index) in items.Select((item, index) => (item, index + 1)))
        {
            Row(sheet, row++, index, item.Mark, item.Level, item.Type, item.Material,
                Num(Math.Round(item.BMm), "0"), Num(Math.Round(item.HMm), "0"), Num(Math.Round(item.LengthM, 3), "0.000"),
                Num(Math.Round(item.VolumeM3, 4), "0.000"), Num(Math.Round(item.FormworkM2, 3), "0.000"));
        }

        TotalRow(sheet, row, string.Empty, "TOTAL", string.Empty, string.Empty, string.Empty, string.Empty, string.Empty,
            Num(Math.Round(items.Sum(i => i.LengthM), 3), "0.000"), Num(Math.Round(items.Sum(i => i.VolumeM3), 4), "0.000"), Num(Math.Round(items.Sum(i => i.FormworkM2), 3), "0.000"));
        return sheet;
    }

    private static StyledSheet Slabs(IReadOnlyList<TakeOffItem> items)
    {
        string[] headers = ["#", "Mark", "Level", "Type", "Material", "Thickness (mm)", "Area (m²)", "Concrete (m³)", "Formwork (m²)"];
        var sheet = Table("Slabs", "SLAB SCHEDULE  -  Concrete Take-Off", headers);
        var row = 3;
        foreach (var (item, index) in items.Select((item, index) => (item, index + 1)))
        {
            Row(sheet, row++, index, item.Mark, item.Level, item.Type, item.Material,
                Num(Math.Round(item.ThicknessMm), "0"), Num(Math.Round(item.AreaM2, 3), "0.000"), Num(Math.Round(item.VolumeM3, 4), "0.000"), Num(Math.Round(item.FormworkM2, 3), "0.000"));
        }

        TotalRow(sheet, row, string.Empty, "TOTAL", string.Empty, string.Empty, string.Empty, string.Empty,
            Num(Math.Round(items.Sum(i => i.AreaM2), 3), "0.000"), Num(Math.Round(items.Sum(i => i.VolumeM3), 4), "0.000"), Num(Math.Round(items.Sum(i => i.FormworkM2), 3), "0.000"));
        return sheet;
    }

    private static StyledSheet Summary(IReadOnlyList<TakeOffItem> items, string sourceFile, DateTime when)
    {
        var sheet = Table("Summary", "PROJECT SUMMARY  -  Material Take-Off", ["Category", "Count", "Concrete (m³)", "Formwork (m²)", "Steel est. (kg)"]);
        var row = 3;
        var all = new List<TakeOffTotals>();
        foreach (var (label, kind) in new[] { ("Columns", TakeOffKind.Column), ("Beams", TakeOffKind.Beam), ("Slabs", TakeOffKind.Slab) })
        {
            var totals = InpQuantities.Totals(items, kind);
            all.Add(totals);
            Row(sheet, row++, label, totals.Count, Num(Math.Round(totals.VolumeM3, 3), "0.000"), Num(Math.Round(totals.FormworkM2, 3), "0.000"), Num(Math.Round(totals.SteelKg, 1), "0.0"));
        }

        TotalRow(sheet, row, "TOTAL", all.Sum(t => t.Count), Num(Math.Round(all.Sum(t => t.VolumeM3), 3), "0.000"),
            Num(Math.Round(all.Sum(t => t.FormworkM2), 3), "0.000"), Num(Math.Round(all.Sum(t => t.SteelKg), 1), "0.0"));
        row += 2;
        var steel = string.Create(CultureInfo.InvariantCulture, $"{InpQuantities.SteelColumn}/{InpQuantities.SteelBeam}/{InpQuantities.SteelSlab}");
        foreach (var (label, value) in new (string, object)[]
                 {
                     ("Source file", System.IO.Path.GetFileName(sourceFile)),
                     ("Generated", when.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)),
                     (string.Empty, string.Empty),
                     ("Assumptions", string.Empty),
                     ("Concrete rate (Rs/m³)", InpQuantities.RateConcrete),
                     ("Formwork rate (Rs/m²)", InpQuantities.RateFormwork),
                     ("Steel rate (Rs/kg)", InpQuantities.RateSteel),
                     ("Steel est. kg/m³ (col/beam/slab)", steel),
                     ("Concrete volume basis", "Net solid (after joins)"),
                     ("Note", "Formwork & steel are estimates."),
                 })
        {
            sheet.Set(row, 1, label);
            sheet.Set(row, 2, value);
            row++;
        }

        return sheet;
    }

    private static StyledSheet Bill(IReadOnlyList<TakeOffItem> items)
    {
        var sheet = Table("BOQ", "BILL OF QUANTITIES", ["Item", "Description", "Unit", "Quantity", "Rate (Rs)", "Amount (Rs)"]);
        var lines = InpQuantities.Bill(items);
        var row = 3;
        foreach (var line in lines)
        {
            sheet.Set(row, 1, line.Item, Body);
            sheet.Set(row, 2, line.Description, Body);
            sheet.Set(row, 3, line.Unit, Body);
            sheet.Set(row, 4, line.Quantity, Body with { NumberFormat = "#,##0.000" });
            sheet.Set(row, 5, line.Rate, Body with { NumberFormat = Rupees });
            sheet.SetFormula(row, 6, string.Create(CultureInfo.InvariantCulture, $"=D{row}*E{row}"), Body with { NumberFormat = Rupees });
            row++;
        }

        for (var column = 1; column <= 6; column++)
        {
            sheet.Set(row, column, column == 2 ? "GRAND TOTAL" : null, Total);
        }

        sheet.SetFormula(row, 6, string.Create(CultureInfo.InvariantCulture, $"=SUM(F3:F{row - 1})"), Total with { NumberFormat = Rupees });
        return sheet;
    }

    private static StyledSheet Table(string name, string title, string[] headers)
    {
        var sheet = new StyledSheet(name) { FreezeRows = 2, AutoFitWidths = (6, 48) };
        sheet.Set(1, 1, title, Title);
        sheet.Merge(1, 1, 1, headers.Length);
        for (var column = 0; column < headers.Length; column++)
        {
            sheet.Set(2, column + 1, headers[column], Head);
        }

        return sheet;
    }

    private static (double Value, string Format) Num(double value, string format) => (value, format);

    private static void Row(StyledSheet sheet, int row, params object[] values) => Put(sheet, row, Body, values);

    private static void TotalRow(StyledSheet sheet, int row, params object[] values) => Put(sheet, row, Total, values);

    private static void Put(StyledSheet sheet, int row, CellStyle style, object[] values)
    {
        for (var column = 0; column < values.Length; column++)
        {
            if (values[column] is (double number, string format))
            {
                sheet.Set(row, column + 1, number, style with { NumberFormat = format });
            }
            else
            {
                sheet.Set(row, column + 1, values[column], style);
            }
        }
    }
}
