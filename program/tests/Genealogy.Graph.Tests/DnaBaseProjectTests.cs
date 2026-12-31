using FluentAssertions;
using Genealogy.Dna.TreeBuilder;
using Genealogy.Graph.Importers;
using Xunit;

namespace Genealogy.Graph.Tests;

public class DnaBaseProjectTests
{
    private static readonly Guid Home = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly Guid MatchA = Guid.Parse("AAAAAAAA-AAAA-AAAA-AAAA-AAAAAAAAAAAA");
    private static readonly Guid Dup = Guid.Parse("BBBBBBBB-BBBB-BBBB-BBBB-BBBBBBBBBBBB");
    private static readonly Guid TreeOnly = Guid.Parse("CCCCCCCC-CCCC-CCCC-CCCC-CCCCCCCCCCCC");

    private static string WriteGedcom()
    {
        var path = Path.Combine(Path.GetTempPath(), $"dnabase-{Guid.NewGuid():N}.ged");
        File.WriteAllText(path, $"""
            0 HEAD
            1 GEDC
            2 VERS 5.5.1
            0 @I1@ INDI
            1 NAME Synthetic /Match/
            1 BIRT
            2 DATE 1 JAN 1955
            1 DEAT
            2 DATE 1 JAN 2020
            1 EVEN
            2 TYPE DNA Markers
            2 DESC {MatchA}
            0 @I2@ INDI
            1 NAME Duplicate /One/
            1 EVEN
            2 TYPE DNA Markers
            2 DESC {Dup}
            0 @I3@ INDI
            1 NAME Duplicate /Two/
            1 EVEN
            2 TYPE DNA Markers
            2 DESC {Dup}
            0 @I4@ INDI
            1 NAME Tree /Only/
            1 EVEN
            2 TYPE DNA Markers
            2 DESC {TreeOnly}
            0 @I5@ INDI
            1 NAME Home /Kit/
            0 TRLR
            """);
        return path;
    }

    [Fact]
    public void BlankBaseDnaFirstThenGedcomAutoLinksByMarkersGuid()
    {
        var project = new DnaBaseProject("test");
        project.Stage.Should().Be(DnaBaseStage.Blank);
        project.Tree.Should().BeNull();

        // DNA first: kits/matches into the blank base, no tree yet.
        project.ImportDna(new DnaObservationSet(
            [new(Home, "Home Kit", DnaService.Ancestry, true),
             new(MatchA, "Match A", DnaService.Ancestry),
             new(Dup, "Dup Kit", DnaService.Ancestry)],
            [new(Home, MatchA, 229, 12, DnaService.Ancestry)], []),
            "synthetic matches.csv");
        project.Stage.Should().Be(DnaBaseStage.DnaImported);
        var act = () => project.Reconcile();
        act.Should().Throw<InvalidOperationException>().WithMessage("*GEDCOM*");

        // GEDCOM second, then reconcile by DNA Markers GUID cheat/key.
        var path = WriteGedcom();
        try
        {
            project.ImportTreeFile(path);
            project.Stage.Should().Be(DnaBaseStage.TreeImported);
            var report = project.Reconcile();
            project.Stage.Should().Be(DnaBaseStage.Reconciled);
            report.AutoLinked.Should().ContainSingle()
                .Which.Should().Match<KitTreeLink>(l =>
                    l.KitId == MatchA && l.TreeXref == "@I1@"
                    && l.Basis == "DNA-Markers-GUID");
            // Duplicate marker GUID: reported, NOT linked.
            report.DuplicateTreeMarkerGuids.Should().ContainSingle().Which.Should().Be(Dup);
            project.Links.Should().NotContain(l => l.KitId == Dup);
            // Home kit has a same-named tree person but no marker GUID:
            // never name-only, stays unmatched.
            report.UnmatchedKitGuids.Should().Contain(Home);
            report.UnmatchedTreeMarkerGuids.Should().Contain(TreeOnly);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void ConfirmLinkRequiresNoteAndReconcilesPlacements()
    {
        var project = new DnaBaseProject("test");
        project.ImportDna(new DnaObservationSet(
            [new(Home, "Home Kit", DnaService.Ancestry, true),
             new(MatchA, "Match A", DnaService.Ancestry)],
            [new(Home, MatchA, 229, 12, DnaService.Ancestry)], []), "synthetic");
        var path = WriteGedcom();
        try
        {
            project.ImportTreeFile(path);
            var act = () => project.ConfirmLink(Home, "@I5@", "");
            act.Should().Throw<ArgumentException>().WithMessage("*confirmation*");
            project.ConfirmLink(Home, "@I5@", "project author confirmed home kit owner.");
            var placement = new PlacementProposal
            {
                PlacementId = "p1", HomeKitId = Home, MatchKitId = MatchA,
                MatchKitName = "Match A", SharedCentimorgans = 229, SegmentCount = 12,
                Candidates = [], MatchSidePathNodeIds = [], HomeSidePathNodeIds = [],
                Evidence = [], Confidence = 0.8, Tier = ConfidenceTier.Strong,
            };
            var report = project.Reconcile([placement]);
            report.ConfirmedLinked.Should().ContainSingle()
                .Which.KitId.Should().Be(Home);
            report.PlacementReconciliations.Should().ContainSingle()
                .Which.Should().Contain("Synthetic Match")
                .And.Contain("placed != accepted");
            placement.State.Should().Be(ProposalState.Proposed); // unchanged by reconcile
        }
        finally { File.Delete(path); }
    }
}
