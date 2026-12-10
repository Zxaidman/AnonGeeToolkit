using AnonGee.Core.Rebar;

namespace AnonGee.Core.Tests.Rebar;

public sealed class RevisionAndLayoutTests
{
    private static BarRecord Rec(long id, string mark, string member = "B1", string level = "Level 1", int dia = 12, int length = 1000, int count = 2) =>
        BarScheduleBuilder.Build([new RawBar
        {
            ElementId = id, BarMark = mark, MemberName = member, MemberType = "Beam", FloorLevel = level,
            DiameterMm = dia, ShapeName = "M_00", CuttingLengthMm = length, NumberOfBars = count,
        }], RebarStandards.IS).Records[0];

    [Fact]
    public void Compare_classifies_new_changed_deleted_and_same()
    {
        var previous = new[] { Rec(1, "A"), Rec(2, "B"), Rec(3, "C") };
        var json = RevisionTracker.ToSidecarJson(previous, "IS", new Dictionary<string, string> { ["project_name"] = "P" }, new DateTime(2026, 1, 2, 3, 4, 5));
        var fingerprints = RevisionTracker.ParseSidecar(json);
        Assert.Equal(3, fingerprints.Count);

        var current = new[] { Rec(1, "A"), Rec(2, "B", length: 1500), Rec(4, "D") };
        var comparison = RevisionTracker.Compare(current, fingerprints);
        Assert.Equal(new RevisionSummary(New: 1, Changed: 1, Deleted: 1, Same: 1), comparison.Summary);
        Assert.Equal(BarChange.Same, comparison.ForRow(current[0]));
        Assert.Equal(BarChange.Changed, comparison.ForRow(current[1]));
        Assert.Equal(BarChange.New, comparison.ForRow(current[2]));
        Assert.Equal(BarChange.Deleted, comparison.Simple["C|B1|Level 1"]);
    }

    [Fact]
    public void Without_a_previous_export_every_bar_is_new()
    {
        var comparison = RevisionTracker.Compare([Rec(1, "A"), Rec(2, "B")], null);
        Assert.Equal(2, comparison.Summary.New);
        Assert.Equal(2, comparison.Summary.Total);
    }

    [Fact]
    public void Reads_python_written_sidecars()
    {
        const string json = """
            {"export_date": "2025-01-01T10:00:00", "standard": "IS", "metadata": {},
             "bars": {"Level 1|Beam|B1|A|1": {"hash": "abc", "diameter_mm": 12, "total_weight": 1.5}}}
            """;
        Assert.Equal("abc", RevisionTracker.ParseSidecar(json)["Level 1|Beam|B1|A|1"]);
    }

    [Fact]
    public void Sidecar_sits_beside_the_workbook()
    {
        var path = Path.Combine("out", "BBS.xlsx");
        Assert.Equal(Path.Combine("out", "BBS.bbs_rev"), RevisionTracker.SidecarPath(path));
    }

    [Fact]
    public void Save_and_load_round_trip()
    {
        var dir = Directory.CreateTempSubdirectory("anongee-bbs-");
        try
        {
            var workbook = Path.Combine(dir.FullName, "BBS.xlsx");
            Assert.Null(RevisionTracker.LoadPrevious(workbook));
            RevisionTracker.Save([Rec(1, "A")], workbook, "IS");
            var loaded = RevisionTracker.LoadPrevious(workbook);
            Assert.NotNull(loaded);
            Assert.Equal(BarChange.Same, RevisionTracker.Compare([Rec(1, "A")], loaded).Full.Values.Single());
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Fact]
    public void Groups_levels_and_members_naturally()
    {
        var records = new[] { Rec(1, "A", "B10", "Level 10"), Rec(2, "B", "B2", "Level 2"), Rec(3, "C", "B1", "Level 2"), Rec(4, "D", "B2", "Level 2") };
        var both = BbsLayout.Group(records, BbsOrganization.Both);
        Assert.Equal(["Level 2", "Level 10"], both.Select(l => l.FloorLevel));
        Assert.Equal(["B1", "B2"], both[0].Members.Select(m => m.MemberName));
        Assert.Equal(["B", "D"], both[0].Members[1].Records.Select(r => r.BarMark));

        var perFloor = BbsLayout.Group(records, BbsOrganization.PerFloor);
        Assert.All(perFloor, l => Assert.Null(Assert.Single(l.Members).MemberName));

        var perMember = Assert.Single(BbsLayout.Group(records, BbsOrganization.PerMember));
        Assert.Null(perMember.FloorLevel);
        Assert.Equal(["B1", "B2", "B10"], perMember.Members.Select(m => m.MemberName));
    }

    [Fact]
    public void Totals_by_diameter_and_member()
    {
        var records = new[] { Rec(1, "A", dia: 12), Rec(2, "B", dia: 16), Rec(3, "C", "B2", dia: 12) };
        var totals = BbsLayout.ByDiameter(records);
        Assert.Equal([12, 16], totals.Select(t => t.DiameterMm));
        Assert.Equal(4, totals[0].NumberOfBars);
        Assert.Equal(4.0, totals[0].TotalLengthM, 6);
        Assert.Equal("T16", totals[1].Label);

        var level = Assert.Single(BbsLayout.WeightByLevelAndMember(records));
        Assert.Equal(["B1", "B2"], level.Select(r => r.MemberName));
        Assert.Equal(2, level.First().WeightByDiameter.Count);
    }

    [Fact]
    public void Default_file_name() =>
        Assert.Equal("Tower_BBS_BS_20261210", BbsLayout.DefaultFileName(" Tower ", RebarStandards.BS, new DateTime(2026, 12, 10)));
}
