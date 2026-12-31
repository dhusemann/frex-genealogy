using FluentAssertions;
using Genealogy.Dna.TreeBuilder;
using Genealogy.Graph.Cypher;
using Xunit;

namespace Genealogy.Graph.Tests;

public class TreeBuilderTests
{
    private static (DnaObservationSet Obs, TreeBuildResult Build) Synthetic()
    {
        var obs = SyntheticSample.Build();
        return (obs, new DnaTreeBuilder().Build(SyntheticSample.Home, obs));
    }

    [Fact]
    public void ClustersSeparateBySharedMatches()
    {
        var (_, build) = Synthetic();
        build.Clusters.Should().HaveCount(3); // A, B, distant singleton
        // Home excluded as a node, so A and B branches stay separate clusters.
        build.Clusters.Should().Contain(c => c.MemberKitIds.Contains(SyntheticSample.MatchA1)
            && !c.MemberKitIds.Contains(SyntheticSample.MatchB1));
        build.Clusters.Where(c => c.ContainsHomeKit).Should().HaveCount(3);
        build.Clusters.Should().Contain(c =>
            c.MemberKitIds.Count == 1 && c.MemberKitIds[0] == SyntheticSample.Distant);
    }

    [Fact]
    public void DistantLowCmNoSharedIsPossibleOnly()
    {
        var (_, build) = Synthetic();
        var distant = build.Placements.Single(p => p.MatchKitId == SyntheticSample.Distant);
        distant.Tier.Should().Be(ConfidenceTier.PossibleOnly);
        distant.State.Should().Be(ProposalState.PossibleOnly);
    }

    [Fact]
    public void PlacedIsNotAcceptedUntilApproved()
    {
        var (_, build) = Synthetic();
        build.Placements.Should().OnlyContain(p => p.State != ProposalState.Accepted);
        var review = new ProposalReview(build);
        var p = build.Placements.OrderByDescending(x => x.Confidence).First();
        p.State.Should().Be(ProposalState.Placed);
        review.Approve(p.PlacementId);
        p.State.Should().Be(ProposalState.Accepted);
    }

    [Fact]
    public void ApprovalCreditsReconstructedKitsOnPath()
    {
        var (_, build) = Synthetic();
        var review = new ProposalReview(build);
        var p = build.Placements.Single(x => x.MatchKitId == SyntheticSample.MatchA1);
        var approval = review.Approve(p.PlacementId, "looks right");
        approval.ReconstructedKits.Should().NotBeEmpty();
        approval.ReconstructedKits.Should().OnlyContain(k =>
            k.Kind == Genealogy.Dna.Reconstruction.KitKind.ReconstructedVirtual &&
            k.Segments.Any(s => s.SourceTestedKitId == SyntheticSample.MatchA1));
        // Idempotent second approval: no duplicate credit.
        var again = review.Approve(p.PlacementId);
        again.ReconstructedKits.Sum(k => k.Segments.Count)
            .Should().Be(approval.ReconstructedKits.Sum(k => k.Segments.Count));
    }

    [Fact]
    public void RejectionGivesNoCredit()
    {
        var (_, build) = Synthetic();
        var review = new ProposalReview(build);
        var p = build.Placements.First();
        review.Reject(p.PlacementId, "wrong branch");
        p.State.Should().Be(ProposalState.Rejected);
        review.ReconstructedKits.Should().BeEmpty();
    }

    [Fact]
    public void CandidatesContainExpectedRelationships()
    {
        RelationshipRanges.CandidatesFor(229).Select(c => c.Candidate.Name)
            .Should().Contain("2nd cousin");
        RelationshipRanges.CandidatesFor(866).First().Candidate.Name
            .Should().Be("1st cousin");
        RelationshipRanges.CandidatesFor(12).Should().NotBeEmpty();
    }

    [Fact]
    public void MrcaCoupleAndConnectorPathProposed()
    {
        var (_, build) = Synthetic();
        var p = build.Placements.Single(x => x.MatchKitId == SyntheticSample.MatchA1);
        p.MrcaCoupleNodeIdA.Should().NotBeNull();
        p.MatchSidePathNodeIds.First().Should().Be($"kit:{SyntheticSample.MatchA1:D}");
        p.MatchSidePathNodeIds.Last().Should().Be(p.MrcaCoupleNodeIdA);
        build.ProposedPeople.Should().Contain(x => x.Role == ProposedNodeRole.Connector);
        build.ProposedEdges.Should().Contain(e => e.Kind == ProposedEdgeKind.Spouse);
        // Unknowns are labelled unknown, never invented names.
        build.ProposedPeople.Where(x => x.Role != ProposedNodeRole.MatchKit &&
                x.Role != ProposedNodeRole.HomeKit)
            .Should().OnlyContain(x => x.Label.StartsWith("Unknown"));
    }

    [Fact]
    public void SameNameDifferentGuidNeverMerged()
    {
        var home = Guid.NewGuid(); var a = Guid.NewGuid(); var b = Guid.NewGuid();
        var csv = "kit_guid,kit_name,match_guid,match_name,shared_cm,segments\n" +
            $"{home},Home,{a},C. W.,100,5\n{home},Home,{b},C. W.,90,4\n";
        var set = DnaCsvImporter.ImportMatches(csv, home);
        set.Kits.Should().HaveCount(3);
        set.Kits.Count(k => k.KitName == "C. W.").Should().Be(2);
    }

    [Fact]
    public void CsvImportAndSharedMatches()
    {
        var obs = SyntheticSample.Build();
        var csv = "kit_guid,kit_name,match_guid,match_name,shared_cm,segments,service\n" +
            $"{SyntheticSample.Home},Home,{SyntheticSample.MatchA1},A1,229,12,Ancestry\n";
        var set = DnaCsvImporter.ImportMatches(csv, SyntheticSample.Home);
        set.Matches.Should().ContainSingle().Which.SharedCentimorgans.Should().Be(229);
        obs.SharedMatchKits(SyntheticSample.Home, SyntheticSample.MatchA1)
            .Should().Contain([SyntheticSample.MatchA2, SyntheticSample.MatchA3]);
    }

    [Fact]
    public void CypherProjectionQueriesProposals()
    {
        var (obs, build) = Synthetic();
        var graph = new CypherGraph().AddTreeBuild(build, obs);
        var executor = new CypherExecutor(graph);
        var rows = executor.Execute(
            "MATCH (p:Proposal)-[:PLACEMENT_FOR]->(k:Kit) WHERE p.tier = 'PossibleOnly' RETURN p.matchKitName AS kit").Rows;
        rows.Should().ContainSingle().Which["kit"].Should().Be("Synthetic Distant");
        executor.Execute(
            "MATCH (a:Person)-[:PROPOSED_PARENT_OF]->(b:Person) RETURN a.name AS parent")
            .Rows.Should().NotBeEmpty();
        executor.Execute(
            "MATCH (k:Kit)-[:IN_CLUSTER]->(c:Cluster) WHERE c.containsHomeKit = true RETURN k.ownerName AS kit")
            .Rows.Should().NotBeEmpty();
    }
}
