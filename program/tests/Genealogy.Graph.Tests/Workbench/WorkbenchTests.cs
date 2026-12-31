using FluentAssertions;
using Genealogy.Graph.Workbench;
using Xunit;

namespace Genealogy.Graph.Tests.Workbench;

public class WorkbenchTests
{
    [Fact]
    public void Card_OneBirthOneDeath_ConflictsStayUnderneath()
    {
        var (wb, _, _) = SyntheticWorkbenchFixture.Build();
        var card = wb.Card(SyntheticWorkbenchFixture.Elias, "Elias Nathan Hartwell");
        card.Birth!.Value.Should().Be("abt 1824");
        card.Death!.Value.Should().Be("1880");
        card.Conclusions.Keys.Should().OnlyHaveUniqueItems();
        wb.Conflicts(SyntheticWorkbenchFixture.Elias)
            .Select(c => c.Predicate).Should().Contain(AssertionPredicate.Parents);
    }

    [Fact]
    public void Elias_AshfordBeatsMercer_DnaNonAlignmentIsNegative()
    {
        var (wb, _, _) = SyntheticWorkbenchFixture.Build();
        var c = wb.Conclude(SyntheticWorkbenchFixture.Elias, AssertionPredicate.Parents);
        c.Value.Should().Be(SyntheticWorkbenchFixture.AshfordParents);
        c.HasConflict.Should().BeTrue();
        var mercer = wb.Score(SyntheticWorkbenchFixture.Elias, AssertionPredicate.Parents)
            .Single(s => s.Value == SyntheticWorkbenchFixture.MercerParents);
        mercer.Score.Should().BeLessThan(0);
        mercer.Reasons.Should().Contain(r => r.Contains("does not align"));
        mercer.Reasons.Should().Contain(r => r.Contains("negative evidence"));
    }

    [Fact]
    public void Elias_Marriage1845Beats1862_NoChildBirthAnomaly()
    {
        var (wb, _, _) = SyntheticWorkbenchFixture.Build();
        wb.Conclude(SyntheticWorkbenchFixture.Elias, AssertionPredicate.MarriageDate)
            .Value.Should().StartWith("8 Mar 1845");
    }

    [Fact]
    public void LowCmAlignment_IsWeakAndCapped()
    {
        var d = new DnaAlignment("p", AssertionPredicate.Parents, "X", true, 30, 11, 18, "low teens");
        d.IsWeakLowCm.Should().BeTrue();
        d.Label.Should().Contain("weak");
        var wb = new AssertionWorkbench();
        wb.Add(d);
        wb.Score("p", AssertionPredicate.Parents)[0].Score.Should().BeLessThanOrEqualTo(0.75);
    }

    [Fact]
    public void OnlineTreeCommonAcceptance_WeighsLittle()
    {
        var wb = new AssertionWorkbench();
        for (var i = 0; i < 9; i++)
            wb.Add(Assertion.New("p", AssertionPredicate.Parents, "Copied", "online tree", "tree", EvidenceKind.OnlineTree, 1));
        wb.Add(Assertion.New("p", AssertionPredicate.Parents, "Record", "county record", "Project author", EvidenceKind.PrimaryRecord, 1));
        wb.Conclude("p", AssertionPredicate.Parents).Value.Should().Be("Record");
    }

    [Fact]
    public void NegativeEvidence_OnlyCountsWithExpectedRecord()
    {
        var (wb, _, _) = SyntheticWorkbenchFixture.Build();
        wb.Negative.Should().ContainSingle()
            .Which.ExpectedIfTrue.Should().Contain("Mercer");
    }

    [Fact]
    public void Fan_CedarCluster_AshfurdAshfordSignals()
    {
        var (_, fan, _) = SyntheticWorkbenchFixture.Build();
        var cluster = fan.Cluster(SyntheticWorkbenchFixture.Elias, "Cedar", 1850);
        cluster.Should().NotBeEmpty();
        fan.SurnameSignals(SyntheticWorkbenchFixture.Elias)
            .Select(s => s.Surname).Should().Contain("Linden");
        cluster.Select(l => l.OtherName).Should().Contain(n => n.Contains("Ashfurd"));
    }

    [Fact]
    public void Cemetery_Adjacency_SharedMonumentSameLotAdjacentSection()
    {
        var (_, _, cemetery) = SyntheticWorkbenchFixture.Build();
        var adj = cemetery.Adjacency("synthetic-a");
        adj[0].B.PersonId.Should().Be("synthetic-b");
        adj[0].Basis.Should().Contain("shared monument");
        adj.Select(a => a.B.PersonId).Should().NotContain("synthetic-d"); // other section
    }

    [Fact]
    public void Cemetery_FeedsFan_AsCemeteryNeighborWithSexton()
    {
        var (_, _, cemetery) = SyntheticWorkbenchFixture.Build();
        var links = cemetery.ToFanLinks("synthetic-a").ToList();
        links.Should().Contain(l => l.Relation == FanRelation.CemeteryNeighbor
            && l.Evidence.Contains("sexton"));
    }

    [Fact]
    public void ForensicMode_IsSetting_TeamRolesGateSigning()
    {
        var settings = new ForensicSettings(Enabled: true,
            Team: new Dictionary<string, TeamRole>
            {
                ["Project author"] = TeamRole.LeadReviewer,
                ["Helper"] = TeamRole.Collector,
            });
        settings.Can("Project author", "sign-report").Should().BeTrue();
        settings.Can("Helper", "sign-report").Should().BeFalse();
        settings.Can("Helper", "collect").Should().BeTrue();
        new ForensicSettings(Enabled: false).Can("anyone", "sign-report").Should().BeTrue();
    }

    [Fact]
    public void ForensicReport_NoCredentialClaim_LeadOnly()
    {
        var (wb, fan, _) = SyntheticWorkbenchFixture.Build();
        var settings = new ForensicSettings(Enabled: true,
            Team: new Dictionary<string, TeamRole> { ["Project author"] = TeamRole.LeadReviewer });
        var report = ForensicReport.Build(wb, fan, SyntheticWorkbenchFixture.Elias,
            "Elias Nathan Hartwell", settings, "Project author", consentOnFile: true, custodyLogged: true);
        report.Should().Contain("does not claim a forensic");
        report.Should().Contain(SyntheticWorkbenchFixture.AshfordParents);
        report.Should().Contain("FAN cluster");
        var act = () => ForensicReport.Build(wb, fan, SyntheticWorkbenchFixture.Elias,
            "Elias Nathan Hartwell", settings, "Helper");
        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void LivingCard_Masked()
    {
        var wb = new AssertionWorkbench();
        wb.Card("p", "Real Name", living: true).MaskedName.Should().Be("Living");
    }
}
