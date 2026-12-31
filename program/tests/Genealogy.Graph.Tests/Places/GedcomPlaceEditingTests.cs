using FluentAssertions;
using Genealogy.Graph.Places;
using Xunit;

namespace Genealogy.Graph.Tests.Places;

public class GedcomPlaceEditingTests
{
    private static readonly string[] Gedcom =
    [
        "0 HEAD", "1 GEDC", "2 VERS 5.5.1",
        "0 @I1@ INDI", "1 NAME Synthetic /One/",
        "1 BIRT", "2 DATE 1 JAN 1900", "2 PLAC Quincy, Adams County, IL",
        "1 DEAT", "2 PLAC Quincy, Adams County, IL",
        "3 MAP", "4 LATI N1.000000", "4 LONG W2.000000",
        "2 ADDR Old Street",
        "1 BURI", "2 PLAC Nowhere, ZZ",
        "0 TRLR",
    ];

    [Fact]
    public void DistinctPlaces_EditOnce_PreviewDiffAndLoss()
    {
        var db = PlaceDemo.Build();
        GedcomPlaceEditor.DistinctPlaces(Gedcom)
            .Should().Contain(x => x.Plac.Contains("Quincy") && x.Count == 2);
        var (edits, unresolved) = GedcomPlaceEditor.EditsFromDatabase(db, Gedcom);
        unresolved.Should().ContainSingle(u => u.Contains("Nowhere"));
        var preview = GedcomPlaceEditor.Preview(Gedcom, edits, db);
        preview.Occurrences.Should().Be(2);
        preview.DiffText().Should().Contain("Quincy, Adams, Illinois, USA");
        preview.DiffText().Should().Contain("MAP");
        preview.LossReport.Should().Contain(l => l.Contains("upstream ids"));
    }

    [Fact]
    public void ApplyFile_PlacAddrMapWriteback_BackupOriginal_NeverOverwrite()
    {
        var dir = Directory.CreateDirectory(
            Path.Combine(Path.GetTempPath(), $"frex-ged-{Guid.NewGuid():N}"));
        try
        {
            var input = Path.Combine(dir.FullName, "in.ged");
            var output = Path.Combine(dir.FullName, "out.ged");
            File.WriteAllLines(input, Gedcom);
            var db = new PlaceDatabase();
            var cemetery = db.AddLocal("Demo Cemetery", PlaceKind.Cemetery,
                "Cedar", "Missouri", "USA", lat: 37.1767, lon: -94.3105,
                address: new PlaceAddress("100 Demo Road", PostalCode: "00000",
                    Privacy: PlacePrivacy.Public),
                originalWording: "Demo Cemetery, Cedar Co., Mo.",
                media: [new PlaceMediaRef(PlaceMediaKind.Survey, "survey.pdf")]);
            var edit = new GedcomPlaceEdit("Quincy, Adams County, IL",
                db.FormatFull(cemetery.Guid), cemetery.Guid,
                cemetery.Address, 37.1767, -94.3105);
            var report = GedcomPlaceEditor.ApplyFile(input, output, [edit], db);
            report.OccurrencesChanged.Should().Be(2);
            File.Exists(report.BackupPath).Should().BeTrue();
            File.ReadAllLines(input).Should().Equal(Gedcom);
            var written = File.ReadAllText(output);
            written.Should().Contain("2 PLAC Demo Cemetery, Cedar, Missouri, USA");
            written.Should().Contain("3 MAP");
            written.Should().Contain("4 LATI N37.176700");
            written.Should().Contain("4 LONG W94.310500");
            written.Should().Contain("2 ADDR");
            written.Should().Contain("3 ADR1 100 Demo Road");
            written.Should().NotContain("Old Street");
            written.Should().Contain("2 PLAC Nowhere, ZZ");
            report.LossReport.Should().Contain(l => l.Contains("media"));
            Action same = () => GedcomPlaceEditor.ApplyFile(input, input, [edit], db);
            same.Should().Throw<ArgumentException>();
        }
        finally { dir.Delete(recursive: true); }
    }

    [Fact]
    public void PrivateAddress_WithheldFromGedcom()
    {
        var edit = new GedcomPlaceEdit("Old", "Example Town, Adams, Illinois, USA",
            Address: new PlaceAddress("1 Private Lane"));
        var preview = GedcomPlaceEditor.Preview(
            ["0 @I1@ INDI", "1 RESI", "2 PLAC Old"], [edit]);
        preview.DiffText().Should().NotContain("1 Private Lane");
        preview.LossReport.Should().Contain(l => l.Contains("private address withheld"));
    }
}
