using System.Globalization;
using AnonGee.Core.Rebar;
using AnonGee.Excel;

namespace AnonGee.Features.Rebar.BbsGenerator;

/// <summary>Title-block values written to every sheet.</summary>
/// <param name="ProjectName">Project name.</param>
/// <param name="DrawingNo">Drawing number.</param>
/// <param name="PreparedBy">Author.</param>
/// <param name="Date">Date text ("10 Dec 2026").</param>
/// <param name="StandardName">Standard's full name.</param>
/// <param name="Revision">Revision letter.</param>
public sealed record BbsProjectInfo(string ProjectName, string DrawingNo, string PreparedBy, string Date, string StandardName, string Revision)
{
    /// <summary>The values as the revision sidecar's "metadata" section stores them.</summary>
    public IReadOnlyDictionary<string, string> ToMetadata() => new Dictionary<string, string>
    {
        ["project_name"] = ProjectName,
        ["drawing_no"] = DrawingNo,
        ["prepared_by"] = PreparedBy,
        ["date"] = Date,
        ["standard"] = StandardName,
        ["revision"] = Revision,
    };
}

/// <summary>What the workbook contains.</summary>
public sealed record BbsWorkbookOptions
{
    /// <summary>Title block.</summary>
    public required BbsProjectInfo Project { get; init; }

    /// <summary>The schedule's standard (for the shape reference table).</summary>
    public required RebarStandard Standard { get; init; }

    /// <summary>Row grouping of the BBS sheet.</summary>
    public BbsOrganization Organization { get; init; } = BbsOrganization.Both;

    /// <summary>Add a Unit Wt (kg/m) column; otherwise the unit weight is written into each weight formula.</summary>
    public bool ShowUnitWeight { get; init; }

    /// <summary>Write the BBS sheet.</summary>
    public bool IncludeBbsSheet { get; init; } = true;

    /// <summary>Write the Calculation sheet.</summary>
    public bool IncludeCalculationSheet { get; init; } = true;

    /// <summary>Write the Summary sheet.</summary>
    public bool IncludeSummarySheet { get; init; } = true;

    /// <summary>Changes since the previous export, for row highlighting; null for none.</summary>
    public RevisionComparison? Revision { get; init; }
}

/// <summary>
/// Lays out the BBS workbook: BBS sheet (grouped rows with live Excel formulas for lengths,
/// weights and subtotals), Calculation sheet (worked formula per bar and the standard's shape
/// reference) and Summary sheet (weight by level, member and diameter).
/// </summary>
/// <remarks>
/// Ported from <c>output/excel_writer.py</c>; colours, columns and texts are unchanged. Fixes
/// over the Python version: the floor-total formulas were missing their closing bracket and
/// summed member subtotals twice (now <c>SUBTOTAL(9, ...)</c>, which skips nested subtotals),
/// and the chosen organisation is honoured (it was always "both").
/// </remarks>
public static class BbsWorkbookBuilder
{
    // Excel output colours (hex RGB), as the pyRevit tool used. These are file colours, not UI.
    private const string HeaderBg = "141414";
    private const string White = "FFFFFF";
    private const string FloorBg = "E02020";
    private const string MemberBg = "F4F4F6";
    private const string MemberFg = "141414";
    private const string SubtotalBg = "E2E4EA";
    private const string GrandBg = "C0C8D8";
    private const string RowAlt = "F4F4F6";
    private const string NewBg = "DCFCE7";
    private const string ChangedBg = "FEF3C7";
    private const string DeletedBg = "FEE2E2";
    private const string CommonBg = "FFF9C4";
    private const string MetaFg = "555555";
    private const string ThinLine = "C0C8D8";
    private const string MediumLine = "7F8C8D";

    private const string Int = "#,##0";
    private const string Metres = "#,##0.00";
    private const string Kg = "#,##0.000";

    // 1-based column positions on the BBS sheet. Unit Wt (15) exists only when shown; Total Wt is last.
    private const int ColNo = 12;
    private const int ColCut = 13;
    private const int ColLen = 14;
    private const int ColUnitWt = 15;

    private static readonly (string Header, CellAlign Align, string? Format)[] BbsColumns =
    [
        ("#", CellAlign.Center, null),
        ("Bar Mark", CellAlign.Center, null),
        ("Bar Type", CellAlign.Left, null),
        ("Detail", CellAlign.Left, null),
        ("Dia (mm)", CellAlign.Center, null),
        ("Shape Code", CellAlign.Center, null),
        ("A (mm)", CellAlign.Center, Int),
        ("B (mm)", CellAlign.Center, Int),
        ("C (mm)", CellAlign.Center, Int),
        ("D (mm)", CellAlign.Center, Int),
        ("E (mm)", CellAlign.Center, Int),
        ("No. of Bars", CellAlign.Center, Int),
        ("Cut. Length (mm)", CellAlign.Center, Int),
        ("Total Length (m)", CellAlign.Center, Metres),
        ("Unit Wt (kg/m)", CellAlign.Center, Kg),
        ("Total Wt (kg)", CellAlign.Center, Kg),
    ];

    private static readonly string[] DimensionLabels = ["A", "B", "C", "D", "E"];

    /// <summary>Builds the sheets for <paramref name="records"/>.</summary>
    public static IReadOnlyList<StyledSheet> Build(IReadOnlyList<BarRecord> records, BbsWorkbookOptions options)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(options);
        var sheets = new List<StyledSheet>();
        if (options.IncludeBbsSheet)
        {
            sheets.Add(BbsSheet(records, options));
        }

        if (options.IncludeCalculationSheet)
        {
            sheets.Add(CalculationSheet(records, options));
        }

        if (options.IncludeSummarySheet)
        {
            sheets.Add(SummarySheet(records, options.Project));
        }

        return sheets;
    }

    private static StyledSheet NewSheet(string name) =>
        new(name) { DefaultRowHeight = 20, AutoFitWidths = (8, 60) };

    private static CellStyle Title(double size) =>
        new() { Bold = true, FontSize = size, FontColor = White, Fill = HeaderBg, Align = CellAlign.Center };

    private static CellStyle Band(string fill, string fontColor, double size) =>
        new() { Bold = true, FontSize = size, FontColor = fontColor, Fill = fill };

    private static CellStyle HeaderCell(CellAlign align, CellBorder border) => new()
    {
        Bold = true, FontColor = White, Fill = HeaderBg, Align = align, Border = border,
        BorderColor = border == CellBorder.Medium ? MediumLine : ThinLine,
    };

    /// <summary>A table cell as the Python <c>_set_row</c> styled it: columns after the 4th centred, thin border.</summary>
    private static CellStyle Body(int column, string? fill = null, bool bold = false, string? format = null, CellAlign? align = null) => new()
    {
        Bold = bold,
        FontColor = "000000",
        Fill = fill,
        Align = align ?? (column > 4 ? CellAlign.Center : CellAlign.Left),
        NumberFormat = format,
        Border = CellBorder.Thin,
        BorderColor = ThinLine,
    };

    private static string Col(int column)
    {
        var name = string.Empty;
        for (var n = column; n > 0; n = (n - 1) / 26)
        {
            name = (char)('A' + ((n - 1) % 26)) + name;
        }

        return name;
    }

    private static string F(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);

    private static StyledSheet BbsSheet(IReadOnlyList<BarRecord> records, BbsWorkbookOptions options)
    {
        var columns = options.ShowUnitWeight ? BbsColumns : BbsColumns.Where((_, i) => i != ColUnitWt - 1).ToArray();
        var n = columns.Length;
        var wtCol = n;
        var project = options.Project;
        var sheet = NewSheet("BBS");

        sheet.Set(1, 1, $"BAR BENDING SCHEDULE — {project.ProjectName}", Title(13));
        sheet.Merge(1, 1, 1, n);

        string[] meta =
        [
            $"Drawing No: {project.DrawingNo}", $"Prepared By: {project.PreparedBy}", $"Date: {project.Date}",
            $"Standard: {project.StandardName}", $"Rev: {project.Revision}",
        ];
        var perBlock = Math.Max(1, n / meta.Length);
        for (var i = 0; i < meta.Length; i++)
        {
            var c1 = (i * perBlock) + 1;
            if (c1 > n)
            {
                break;
            }

            var c2 = Math.Min(c1 + perBlock - 1, n);
            sheet.Set(2, c1, meta[i], new CellStyle { FontSize = 9, FontColor = MetaFg });
            if (c2 > c1)
            {
                sheet.Merge(2, c1, 2, c2);
            }
        }

        for (var c = 0; c < n; c++)
        {
            sheet.Set(4, c + 1, columns[c].Header, HeaderCell(columns[c].Align, CellBorder.Medium));
        }

        sheet.FreezeRows = 4;

        var row = 5;
        var serial = 0;
        foreach (var level in BbsLayout.Group(records, options.Organization))
        {
            sheet.Set(row, 1, level.FloorLevel is null ? "  ALL LEVELS" : $"  LEVEL: {level.FloorLevel.ToUpper(CultureInfo.CurrentCulture)}", Band(FloorBg, White, 11));
            sheet.Merge(row, 1, row, n);
            row++;
            var floorStart = row;

            foreach (var member in level.Members)
            {
                if (member.MemberName is not null)
                {
                    sheet.Set(row, 1, $"    {member.MemberType}: {member.MemberName}", Band(MemberBg, MemberFg, 10));
                    sheet.Merge(row, 1, row, n);
                    row++;
                }

                var memberStart = row;
                for (var i = 0; i < member.Records.Count; i++)
                {
                    var r = member.Records[i];
                    serial++;
                    var fill = (options.Revision?.ForRow(r)) switch
                    {
                        BarChange.New => NewBg,
                        BarChange.Changed => ChangedBg,
                        BarChange.Deleted => DeletedBg,
                        _ => i % 2 == 1 ? RowAlt : White,
                    };
                    WriteBarRow(sheet, row, serial, r, options.ShowUnitWeight, columns, fill);
                    row++;
                }

                if (member.MemberName is not null)
                {
                    WriteTotalRow(sheet, row, n, $"Subtotal — {member.MemberName}", SubtotalBg, wtCol, memberStart, row - 1);
                    row++;
                }
            }

            var label = level.FloorLevel is null ? "Total — all levels" : $"Floor Total — {level.FloorLevel}";
            WriteTotalRow(sheet, row, n, label, GrandBg, wtCol, floorStart, row - 1);
            row += 2;
        }

        row++;
        sheet.Set(row, 1, "GRAND TOTAL BY DIAMETER (STATIC SUMMARY)", Title(11));
        sheet.Merge(row, 1, row, n);
        row++;

        string[] diaHeaders = ["Diameter", "Total Length (m)", "Total Weight (kg)"];
        for (var c = 1; c <= n; c++)
        {
            sheet.Set(row, c, c <= diaHeaders.Length ? diaHeaders[c - 1] : null, HeaderCell(c > 4 ? CellAlign.Center : CellAlign.Left, CellBorder.Thin));
        }

        row++;
        foreach (var total in BbsLayout.ByDiameter(records))
        {
            WriteDiameterRow(sheet, row++, n, total.Label, total.TotalLengthM, total.TotalWeightKg, fill: null);
        }

        WriteDiameterRow(sheet, row, n, "TOTAL", records.Sum(r => r.TotalLengthM), records.Sum(r => r.TotalWeightKg), GrandBg);
        return sheet;
    }

    private static void WriteBarRow(StyledSheet sheet, int row, int serial, BarRecord r, bool showUnitWeight, (string Header, CellAlign Align, string? Format)[] columns, string fill)
    {
        var values = new List<object?>
        {
            serial, r.BarMark, r.BarTypeName, r.BarDetail, r.DiameterMm, r.ShapeCode,
        };
        values.AddRange(DimensionLabels.Select(l => (object?)r.Dim(l)));
        values.Add(r.NumberOfBars);
        values.Add(r.CuttingLengthMm);
        values.Add(null); // Total length: formula below.
        if (showUnitWeight)
        {
            values.Add(r.UnitWeightKgPerM);
        }

        values.Add(null); // Total weight: formula below.

        for (var c = 1; c <= values.Count; c++)
        {
            sheet.Set(row, c, values[c - 1], Body(c, fill, format: columns[c - 1].Format));
        }

        // Live formulas, so a manual edit of No. of Bars or Cut. Length in Excel recalculates.
        sheet.SetFormula(row, ColLen, F($"{Col(ColNo)}{row}*{Col(ColCut)}{row}/1000"), Body(ColLen, fill, format: Metres));
        var weight = showUnitWeight
            ? F($"{Col(ColLen)}{row}*{Col(ColUnitWt)}{row}")
            : F($"{Col(ColLen)}{row}*{r.UnitWeightKgPerM}");
        sheet.SetFormula(row, values.Count, weight, Body(values.Count, fill, format: Kg));
    }

    private static void WriteTotalRow(StyledSheet sheet, int row, int n, string label, string fill, int wtCol, int first, int last)
    {
        for (var c = 1; c <= n; c++)
        {
            sheet.Set(row, c, c == 1 ? label : null, Body(c, fill, bold: true));
        }

        if (last < first)
        {
            return;
        }

        // SUBTOTAL(9, ...) ignores other SUBTOTAL cells in its range, so a floor total over member
        // blocks does not count their subtotals a second time.
        sheet.SetFormula(row, ColLen, F($"SUBTOTAL(9,{Col(ColLen)}{first}:{Col(ColLen)}{last})"), Body(ColLen, fill, bold: true, format: Metres));
        sheet.SetFormula(row, wtCol, F($"SUBTOTAL(9,{Col(wtCol)}{first}:{Col(wtCol)}{last})"), Body(wtCol, fill, bold: true, format: Kg));
    }

    private static void WriteDiameterRow(StyledSheet sheet, int row, int n, string label, double lengthM, double weightKg, string? fill)
    {
        var bold = fill is not null;
        sheet.Set(row, 1, label, Body(1, fill, bold));
        sheet.Set(row, 2, lengthM, Body(2, fill, bold, Metres));
        sheet.Set(row, 3, weightKg, Body(3, fill, bold, Kg));
        for (var c = 4; c <= n; c++)
        {
            sheet.Set(row, c, null, Body(c, fill, bold));
        }
    }

    private static StyledSheet CalculationSheet(IReadOnlyList<BarRecord> records, BbsWorkbookOptions options)
    {
        var project = options.Project;
        var sheet = NewSheet("Calculation");
        sheet.Set(1, 1, $"CUTTING LENGTH CALCULATION SHEET — {project.ProjectName}", Title(12));
        sheet.Merge(1, 1, 1, 6);
        sheet.Set(2, 1, $"Standard: {project.StandardName}   |   Date: {project.Date}   |   Prepared By: {project.PreparedBy}");
        sheet.Merge(2, 1, 2, 6);

        string[] headers = ["Bar Mark", "Member", "Dia (mm)", "Shape Code", "Formula / Calculation", "Bend Deduction (mm)"];
        for (var c = 0; c < headers.Length; c++)
        {
            sheet.Set(3, c + 1, headers[c], HeaderCell(c + 1 > 4 ? CellAlign.Center : CellAlign.Left, CellBorder.Medium));
        }

        sheet.FreezeRows = 3;

        var sorted = records
            .OrderBy(r => r.FloorLevel, Core.Text.NaturalComparer.Instance)
            .ThenBy(r => r.MemberName, Core.Text.NaturalComparer.Instance)
            .ThenBy(r => r.BarMark, Core.Text.NaturalComparer.Instance)
            .ToList();
        var row = 4;
        string? currentLevel = null;
        for (var i = 0; i < sorted.Count; i++)
        {
            var r = sorted[i];
            if (r.FloorLevel != currentLevel)
            {
                currentLevel = r.FloorLevel;
                sheet.Set(row, 1, $"  LEVEL: {currentLevel.ToUpper(CultureInfo.CurrentCulture)}", Band(FloorBg, White, 10));
                sheet.Merge(row, 1, row, 6);
                row++;
            }

            var fill = i % 2 == 0 ? RowAlt : White;
            object?[] values = [r.BarMark, $"{r.MemberType}: {r.MemberName}", r.DiameterMm, r.ShapeCode, r.Formula.Replace("\n", "  |  ", StringComparison.Ordinal), r.BendDeductionMm];
            for (var c = 1; c <= values.Length; c++)
            {
                sheet.Set(row, c, values[c - 1], c == 5
                    ? Body(c, fill, align: CellAlign.Left) with { Wrap = true }
                    : Body(c, fill, format: c == 6 ? Int : null));
            }

            row++;
        }

        row += 2;
        var standard = options.Standard;
        sheet.Set(row, 1, "COMMON SHAPE REFERENCE — " + standard.Name, Title(11));
        sheet.Merge(row, 1, row, 6);
        row++;
        string[] refHeaders = ["Shape Code", "Description", "", "", "General Formula", "Notes"];
        for (var c = 0; c < refHeaders.Length; c++)
        {
            sheet.Set(row, c + 1, refHeaders[c], HeaderCell(c + 1 > 4 ? CellAlign.Center : CellAlign.Left, CellBorder.Thin));
        }

        row++;
        foreach (var shape in standard.Shapes)
        {
            var common = standard.CommonShapes.Contains(shape.Code);
            var fill = common ? CommonBg : White;
            object?[] values = [shape.Code, shape.Description, null, null, shape.Formula, common ? "★ Common" : null];
            for (var c = 1; c <= values.Length; c++)
            {
                sheet.Set(row, c, values[c - 1], c == 5 ? Body(c, fill, align: CellAlign.Left) with { Wrap = true } : Body(c, fill));
            }

            row++;
        }

        return sheet;
    }

    private static StyledSheet SummarySheet(IReadOnlyList<BarRecord> records, BbsProjectInfo project)
    {
        var sheet = NewSheet("Summary");
        var diameters = BbsLayout.Diameters(records);
        var n = 3 + diameters.Count + 1;
        sheet.Set(1, 1, $"BBS SUMMARY — {project.ProjectName}", Title(12));
        sheet.Merge(1, 1, 1, Math.Max(n, 4));

        sheet.Set(3, 1, "WEIGHT SUMMARY (kg) BY LEVEL / MEMBER / DIAMETER", new CellStyle { Bold = true, FontSize = 11 });
        var headers = new List<string> { "Level", "Member Type", "Member" };
        headers.AddRange(diameters.Select(BarRecord.DiameterLabelOf));
        headers.Add("Total (kg)");
        WriteHeaderRow(sheet, 4, [.. headers]);

        var kgFormats = Enumerable.Repeat<string?>(null, 3).Concat(Enumerable.Repeat<string?>(Kg, diameters.Count + 1)).ToArray();
        var row = 5;
        var grand = new Dictionary<int, double>();
        foreach (var level in BbsLayout.WeightByLevelAndMember(records))
        {
            var levelTotal = new Dictionary<int, double>();
            foreach (var member in level)
            {
                var values = new List<object?> { member.FloorLevel, member.MemberType, member.MemberName };
                foreach (var d in diameters)
                {
                    var w = member.WeightByDiameter.GetValueOrDefault(d);
                    values.Add(w != 0 ? w : null);
                    levelTotal[d] = levelTotal.GetValueOrDefault(d) + w;
                    grand[d] = grand.GetValueOrDefault(d) + w;
                }

                values.Add(member.TotalKg);
                WriteValues(sheet, row++, [.. values], kgFormats, null);
            }

            var totals = new List<object?> { level.Key, "LEVEL TOTAL", null };
            totals.AddRange(diameters.Select(d => levelTotal.TryGetValue(d, out var w) && w != 0 ? (object?)w : null));
            totals.Add(levelTotal.Values.Sum());
            WriteValues(sheet, row, [.. totals], kgFormats, SubtotalBg);
            row += 2;
        }

        var grandValues = new List<object?> { "GRAND TOTAL", null, null };
        grandValues.AddRange(diameters.Select(d => (object?)grand.GetValueOrDefault(d)));
        grandValues.Add(grand.Values.Sum());
        WriteValues(sheet, row, [.. grandValues], kgFormats, GrandBg);
        row += 3;

        sheet.Set(row++, 1, "DIAMETER SUMMARY", new CellStyle { Bold = true, FontSize = 11 });
        WriteHeaderRow(sheet, row++, ["Diameter", "No. of Bars", "Total Length (m)", "Total Weight (kg)"]);
        string?[] diaFormats = [null, Int, Metres, Kg];
        var byDiameter = BbsLayout.ByDiameter(records);
        foreach (var t in byDiameter)
        {
            WriteValues(sheet, row++, [t.Label, t.NumberOfBars, t.TotalLengthM, t.TotalWeightKg], diaFormats, null);
        }

        WriteValues(sheet, row, ["TOTAL", byDiameter.Sum(t => t.NumberOfBars), byDiameter.Sum(t => t.TotalLengthM), byDiameter.Sum(t => t.TotalWeightKg)], diaFormats, GrandBg);
        return sheet;
    }

    private static void WriteHeaderRow(StyledSheet sheet, int row, string[] headers)
    {
        for (var c = 1; c <= headers.Length; c++)
        {
            sheet.Set(row, c, headers[c - 1], HeaderCell(c > 4 ? CellAlign.Center : CellAlign.Left, CellBorder.Thin));
        }
    }

    private static void WriteValues(StyledSheet sheet, int row, object?[] values, string?[] formats, string? fill)
    {
        for (var c = 1; c <= values.Length; c++)
        {
            sheet.Set(row, c, values[c - 1], Body(c, fill, bold: fill is not null, format: c <= formats.Length ? formats[c - 1] : null));
        }
    }
}
