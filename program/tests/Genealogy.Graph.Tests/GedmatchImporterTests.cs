using System.Text;
using FluentAssertions;
using Genealogy.Dna.Frex;
using Genealogy.Dna.Gedmatch;
using Genealogy.Dna.Reconstruction;
using Genealogy.Graph.Genogram;
using Xunit;

namespace Genealogy.Graph.Tests;

// Synthetic GEDmatch-format fixtures only — invented kit numbers.
public class GedmatchImporterTests
{
    private static byte[] B(string s) => Encoding.UTF8.GetBytes(s);
    private const DnaConsentScope Exchange =
        DnaConsentScope.PlacementWork | DnaConsentScope.SegmentExchange;

    private const string OneToMany =
        "Kit,Name,Total cM,Largest cM,Segments,Generations\n"
        + "BB0000002,Synthetic B,114.2,38.2,4,3.1\n"
        + "CC0000003,Synthetic C,48.9,29.1,2,4.0\n";

    private const string OneToOne =
        "Chr\tStart Location\tEnd Location\tCentimorgans (cM)\tSNPs\n"
        + "1\t10000000\t45000000\t38.2\t8200\n"
        + "7\t60000000\t95000000\t31.4\t6900\n";

    private const string SegmentSearch =
        "Kit1,Kit2,Chr,Start,End,cM,SNPs\n"
        + "AA0000001,BB0000002,1,10000000,45000000,38.2,8200\n"
        + "AA0000001,CC0000003,1,15000000,42000000,29.1,6100\n"
        + "BB0000002,CC0000003,1,18000000,40000000,22.7,4800\n";

    [Fact]
    public void OneToMany_ParsesTotalsAndKitGuids()
    {
        var p = GedmatchImporter.Preview(B(OneToMany), "o.csv");
        p.Kind.Should().Be(GedmatchExportKind.OneToMany);
        p.Matches.Should().HaveCount(2);
        p.Matches[0].TotalCentimorgans.Should().Be(114.2);
        p.Matches[0].KitId.Should().Be(
            GedmatchKitId.FromKitNumber("bb0000002")); // stable, case-free
    }

    [Fact]
    public void OneToOne_TsvNeedsHomeAndMatchKit()
    {
        var p = GedmatchImporter.Preview(B(OneToOne), "o.tsv",
            homeKitNumber: "AA0000001", consent: Exchange);
        // No match-kit column: rows skipped with warning, not guessed.
        p.Segments.Should().BeEmpty();
        p.RowsSkipped.Should().Be(2);
        p.Warnings.Should().NotBeEmpty();
    }

    [Fact]
    public void OneToOne_WithKitColumn_ParsesSegmentsGRCh37()
    {
        var csv = "Kit,Chr,Start,End,cM,SNPs\n"
            + "BB0000002,1,10000000,45000000,38.2,8200\n";
        var p = GedmatchImporter.Preview(B(csv), "o.csv",
            homeKitNumber: "AA0000001", consent: Exchange);
        p.Kind.Should().Be(GedmatchExportKind.OneToOneSegments);
        p.Segments.Should().ContainSingle();
        var s = p.Segments[0];
        s.Build.Should().Be(GenomeBuild.GRCh37);
        s.KitANumber.Should().Be("BB0000002");
        s.KitBNumber.Should().Be("AA0000001");
        s.SourceFileSha256.Should().HaveLength(64);
    }

    [Fact]
    public void SegmentSearch_TriangulationGroupComputed()
    {
        var store = new GedmatchSegmentStore();
        var p = GedmatchImporter.Preview(B(SegmentSearch), "s.csv",
            consent: Exchange);
        p.Kind.Should().Be(GedmatchExportKind.SegmentSearch);
        store.Stage(p);
        var r = store.Confirm(p.PreviewId);
        r.SegmentsAdded.Should().Be(3);
        r.TriangulationGroups.Should().Be(1); // 3 kits overlapping chr1
        store.Segments.Should().OnlyContain(
            s => s.TriangulationGroupId != null);
    }

    [Fact]
    public void TriangulationExport_KeepsImportedGroup()
    {
        var csv = "Kit1,Kit2,Chr,Start,End,cM,SNPs,Group\n"
            + "AA0000001,BB0000002,3,5000000,28000000,24.6,5100,TG-9\n";
        var p = GedmatchImporter.Preview(B(csv), "t.csv", consent: Exchange);
        p.Kind.Should().Be(GedmatchExportKind.Triangulation);
        p.Segments[0].TriangulationGroupId.Should().Be("TG-9");
    }

    [Fact]
    public void Confirm_DedupesReexport_AndPreviewIsSingleUse()
    {
        var store = new GedmatchSegmentStore();
        var p1 = GedmatchImporter.Preview(B(SegmentSearch), "s.csv",
            consent: Exchange);
        store.Stage(p1); store.Confirm(p1.PreviewId);
        var p2 = GedmatchImporter.Preview(B(SegmentSearch), "s.csv",
            consent: Exchange);
        store.Stage(p2);
        var r = store.Confirm(p2.PreviewId);
        r.SegmentsAdded.Should().Be(0);
        r.SegmentsDuplicate.Should().Be(3);
        var act = () => store.Confirm(p2.PreviewId);
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void RawGenotype_Refused()
    {
        var raw = "rsid,chromosome,position,genotype\nrs1,1,100,AA\n";
        var act = () => GedmatchImporter.Preview(B(raw), "raw.csv");
        act.Should().Throw<InvalidDataException>()
            .WithMessage("*Raw genotype data refused*");
    }

    [Fact]
    public void ChromosomeBrowser_ScalesBarsAndColoursGroups()
    {
        var store = new GedmatchSegmentStore();
        var p = GedmatchImporter.Preview(B(SegmentSearch), "s.csv",
            consent: Exchange);
        store.Stage(p); store.Confirm(p.PreviewId);
        var rows = ChromosomeBrowser.Build(store.Segments);
        var chr1 = rows.Single(r => r.Chromosome == "1");
        chr1.Bars.Should().HaveCount(3);
        chr1.Bars[0].StartFraction.Should().BeApproximately(
            10000000.0 / 249250621, 0.0001);
        chr1.Bars.Select(b => b.Color).Distinct().Should().ContainSingle();
        rows.Single(r => r.Chromosome == "2").Bars.Should().BeEmpty();
    }

    [Fact]
    public void GenogramOverlay_AggregatesAndReportsUnmapped()
    {
        var store = new GedmatchSegmentStore();
        var p = GedmatchImporter.Preview(B(SegmentSearch), "s.csv",
            consent: Exchange);
        store.Stage(p); store.Confirm(p.PreviewId);
        var personA = Guid.NewGuid(); var personB = Guid.NewGuid();
        var result = GedmatchGenogramOverlay.Build(store.Segments,
            new Dictionary<string, Guid>
            {
                ["AA0000001"] = personA, ["BB0000002"] = personB,
            });
        result.UnmappedKitNumbers.Should().Equal("CC0000003");
        result.Layer.Matches.Should().ContainSingle()
            .Which.SharedCentimorgans.Should().Be(38.2);
        result.Layer.Kits.Should().HaveCount(2);
        result.Layer.Kits.Should().OnlyContain(k => k.Service == "GEDmatch");
    }

    [Fact]
    public void ReconstructionCredit_ApprovedOnly_NoDoubleCount()
    {
        var store = new GedmatchSegmentStore();
        var p = GedmatchImporter.Preview(B(SegmentSearch), "s.csv",
            consent: Exchange);
        store.Stage(p); store.Confirm(p.PreviewId);
        var connector = Guid.NewGuid();
        var kits = new Dictionary<Guid, ReconstructedKit>();
        var placement = new GedmatchReconstructionCredit.ApprovedPlacement(
            "AA0000001", "BB0000002", [connector]);
        GedmatchReconstructionCredit.Credit(
            store.Segments, [placement], kits).Should().Be(1);
        GedmatchReconstructionCredit.Credit(
            store.Segments, [placement], kits).Should().Be(0);
        kits[connector].Kind.Should().Be(KitKind.ReconstructedVirtual);
        kits[connector].Segments[0].SourceService.Should().Be("GEDmatch");
        // No approved placement = no credit.
        var none = new Dictionary<Guid, ReconstructedKit>();
        GedmatchReconstructionCredit.Credit(store.Segments, [], none)
            .Should().Be(0);
    }

    [Fact]
    public void FrexExport_ObservationsOnly_ConsentWithheld()
    {
        var store = new GedmatchSegmentStore();
        var p = GedmatchImporter.Preview(B(SegmentSearch), "s.csv",
            consent: Exchange);
        store.Stage(p); store.Confirm(p.PreviewId);
        var jsonl = FrexSegmentExchange.ExportJsonl(store.Segments);
        FrexSegmentExchange.Validate(jsonl).Should().BeEmpty();
        jsonl.Should().Contain("GRCh37").And.NotContain("genotype");

        var withheld = store.Segments.Select(s => s with
        {
            Consent = DnaConsentScope.NoRedistribution,
        });
        FrexSegmentExchange.ExportJsonl(withheld)
            .Should().NotContain("segmentObservation");
    }

    [Fact]
    public void FrexValidator_RejectsRawPayloadAndMissingBuild()
    {
        var raw = "{\"type\":\"segmentObservation\",\"build\":\"GRCh37\","
                  + "\"genotype\":\"AA\"}\n";
        FrexSegmentExchange.Validate(raw).Should()
            .Contain(i => i.Contains("raw DNA payload"));
        var noBuild = "{\"type\":\"segmentObservation\",\"chromosome\":\"1\"}\n";
        FrexSegmentExchange.Validate(noBuild).Should()
            .Contain(i => i.Contains("named coordinate build"));
    }
}
