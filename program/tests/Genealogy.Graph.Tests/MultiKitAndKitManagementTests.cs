using FluentAssertions;
using Genealogy.Dna.KitManagement;
using Genealogy.Dna.MultiKit;
using Genealogy.Dna.TreeBuilder;
using Genealogy.Graph.Cypher;
using Xunit;

namespace Genealogy.Graph.Tests;

public class MultiKitAndKitManagementTests
{
    private static Guid G(int n) => Guid.Parse($"00000000-0000-4000-8000-{n:D12}");

    private static DnaObservationSet Obs(
        List<KitObservation> kits, List<MatchObservation> matches) =>
        new(kits, matches, []);

    [Fact]
    public void OnePersonMultipleKitsAcrossServicesPrimaryChoice()
    {
        var registry = new MultiKitRegistry();
        var ancestry = G(1); var mh = G(2); var ged = G(3);
        registry.RegisterKits([
            new(ancestry, "Person A", DnaService.Ancestry),
            new(mh, "Person A MH", DnaService.MyHeritage),
            new(ged, "Person A GED", DnaService.Gedmatch),
        ]);
        var person = registry.CreatePerson("Person A", ancestry, "owner confirmed");
        registry.LinkKitExplicit(person.PersonId, mh, "owner confirmed MH kit");
        registry.LinkKitExplicit(person.PersonId, ged, "owner confirmed GEDmatch upload");
        person.Kits.Should().HaveCount(3);
        person.Services.Should().BeEquivalentTo(
            [DnaService.Ancestry, DnaService.MyHeritage, DnaService.Gedmatch]);
        registry.SetPrimaryKit(person.PersonId, mh);
        person.PrimaryKit!.KitId.Should().Be(mh);
        // GUIDs retained, never merged.
        person.Kits.Select(k => k.KitId).Should().BeEquivalentTo([ancestry, mh, ged]);
    }

    [Fact]
    public void NameAloneNeverLinks()
    {
        var registry = new MultiKitRegistry();
        var a = G(10); var b = G(11);
        var obs = Obs(
            [new(a, "C. W.", DnaService.Ancestry), new(b, "C. W.", DnaService.MyHeritage)],
            []);
        registry.RegisterKits(obs.Kits);
        var proposal = registry.EvaluateCandidate(a, b, obs);
        proposal.State.Should().Be(KitLinkState.NeedsConfirmation);
        registry.TryAutoLink(a, b, obs, out _).Should().BeNull();
        registry.PersonOfKit(a).Should().BeNull();
        registry.PersonOfKit(b).Should().BeNull();
    }

    [Fact]
    public void NearIdenticalCmAcrossSameCombinationAutoLinks()
    {
        var registry = new MultiKitRegistry();
        var a = G(20); var b = G(21); var c1 = G(22); var c2 = G(23);
        var obs = Obs(
            [new(a, "Person A", DnaService.Ancestry), new(b, "P. A.", DnaService.MyHeritage),
             new(c1, "Cousin One"), new(c2, "Cousin Two")],
            [new(a, c1, 229, 12), new(b, c1, 227, 12),
             new(a, c2, 101, 6), new(b, c2, 100, 6)]);
        registry.RegisterKits(obs.Kits);
        var group = registry.TryAutoLink(a, b, obs, out var proposal);
        proposal.State.Should().Be(KitLinkState.EligibleToAutoLink);
        group.Should().NotBeNull();
        group!.Kits.Should().HaveCount(2);
        group.Kits.Should().OnlyContain(
            k => k.LinkBasis == KitLinkBasis.NearIdenticalCmCombination);
    }

    [Fact]
    public void DisagreeingCounterpartBlocksAutoLink()
    {
        var registry = new MultiKitRegistry();
        var a = G(30); var b = G(31); var c1 = G(32); var c2 = G(33);
        var obs = Obs(
            [new(a, "A"), new(b, "A"), new(c1, "C1"), new(c2, "C2")],
            [new(a, c1, 229, 12), new(b, c1, 228, 12),
             new(a, c2, 101, 6), new(b, c2, 40, 3)]);
        registry.RegisterKits(obs.Kits);
        registry.TryAutoLink(a, b, obs, out var proposal).Should().BeNull();
        proposal.State.Should().Be(KitLinkState.NeedsConfirmation);
    }

    [Fact]
    public void DuplicateOrIdenticalTwinWarnsNeverAutoLinks()
    {
        var registry = new MultiKitRegistry();
        var a = G(40); var b = G(41);
        var obs = Obs(
            [new(a, "Twin A", DnaService.Ancestry), new(b, "Twin B", DnaService.Gedmatch)],
            [new(a, b, 3450, 40)]);
        registry.RegisterKits(obs.Kits);
        var proposal = registry.EvaluateCandidate(a, b, obs);
        proposal.State.Should().Be(KitLinkState.NeedsConfirmation);
        proposal.Warnings.Should().Contain(w => w.Contains("identical twins"));
        registry.TryAutoLink(a, b, obs, out _).Should().BeNull();
    }

    [Fact]
    public void CousinLevelDirectMatchBlocksSamePerson()
    {
        var registry = new MultiKitRegistry();
        var a = G(50); var b = G(51);
        var obs = Obs([new(a, "A"), new(b, "A")], [new(a, b, 866, 28)]);
        registry.RegisterKits(obs.Kits);
        registry.EvaluateCandidate(a, b, obs).State.Should().Be(KitLinkState.Blocked);
    }

    [Fact]
    public void ReconstructedKitSeparateNeverPrimary()
    {
        var registry = new MultiKitRegistry();
        var kit = G(60);
        registry.RegisterKit(new(kit, "Person A", DnaService.Ancestry));
        var person = registry.CreatePerson("Person A", kit, "confirmed");
        var reconstructed = registry.EnsureReconstructedKit(person.PersonId);
        person.Kits.Should().ContainSingle();
        reconstructed.Kind.Should().Be(Genealogy.Dna.Reconstruction.KitKind.ReconstructedVirtual);
        var act = () => registry.SetPrimaryKit(person.PersonId, reconstructed.Id);
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void TreeBuilderGroupsMultiKitPersonToOnePlacement()
    {
        var sample = SyntheticSample.Build();
        var a1Mh = G(70);
        var obs = sample with
        {
            Kits = [.. sample.Kits, new(a1Mh, "Synthetic A1 MH", DnaService.MyHeritage)],
            Matches = [.. sample.Matches,
                new(SyntheticSample.Home, a1Mh, 224, 11, DnaService.MyHeritage)],
        };
        var registry = new MultiKitRegistry();
        registry.RegisterKits(obs.Kits);
        var a1 = registry.CreatePerson("Synthetic A1", SyntheticSample.MatchA1, "confirmed");
        registry.LinkKitExplicit(a1.PersonId, a1Mh, "confirmed MH kit");
        var build = new DnaTreeBuilder().Build(SyntheticSample.Home, obs, registry);
        build.Placements.Should().HaveCount(6);
        build.Placements.Count(p => p.MatchKitName == "Synthetic A1").Should().Be(1);
        build.Clusters.Should().HaveCount(3);
        var (groups, _) = registry.GroupMatchesByPerson(obs);
        groups.Should().Contain(g => g.Observations.Count == 2
            && g.Services.Contains(DnaService.MyHeritage));
    }

    [Fact]
    public void CypherTestedByAndManages()
    {
        var manager = new KitManager();
        var kit = G(80);
        manager.RegisterKit(new(kit, "Person A", DnaService.Ancestry), KitControl.Controlled);
        var owner = manager.CreateOwner("Person A", kit, "confirmed");
        var mgr = manager.RegisterManager("Manager M");
        manager.AssignSupport(mgr.ManagerId, owner.PersonId, KitPermission.NotesOnly,
            "owner", "notes only support");
        var graph = new CypherGraph()
            .AddMultiKit(manager.MultiKit)
            .AddKitManagers(manager);
        var executor = new CypherExecutor(graph);
        executor.Execute(
            "MATCH (p:Person)-[r:TESTED_BY]->(k:Kit) RETURN p.name AS person, k.service AS service, r.isPrimary AS primary")
            .Rows.Should().ContainSingle()
            .Which["service"].Should().Be("Ancestry");
        executor.Execute(
            "MATCH (m:Manager)-[r:MANAGES]->(k:Kit) RETURN m.name AS manager, r.permission AS permission")
            .Rows.Should().ContainSingle()
            .Which["permission"].Should().Be("NotesOnly");
    }

    [Fact]
    public void ManagerSupportsManyPeoplePermissionsPerKitManagerNotOwner()
    {
        var manager = new KitManager();
        var kitA = G(90); var kitB = G(91); var kitC = G(92);
        manager.RegisterKit(new(kitA, "A", DnaService.Ancestry), KitControl.Controlled);
        manager.RegisterKit(new(kitB, "B", DnaService.MyHeritage), KitControl.MatchOnly);
        manager.RegisterKit(new(kitC, "C", DnaService.FamilyTreeDna), KitControl.MatchOnly);
        var ownerA = manager.CreateOwner("Person A", kitA, "confirmed");
        var ownerB = manager.CreateOwner("Person B", kitB, "confirmed");
        var ownerC = manager.CreateOwner("Person C", kitC, "confirmed");
        var mgr = manager.RegisterManager("Researcher-like Manager",
            managerPersonId: ownerA.PersonId);
        manager.AssignSupport(mgr.ManagerId, ownerA.PersonId, KitPermission.Controlled,
            "self", "own kit, separate roles");
        manager.AssignSupport(mgr.ManagerId, ownerB.PersonId, KitPermission.NotesOnly,
            "Person B", "notes only");
        manager.AssignSupport(mgr.ManagerId, ownerC.PersonId, KitPermission.ViewOnly,
            "Person C", "view only", kitId: kitC);

        manager.PersonsSupportedBy(mgr.ManagerId).Should().HaveCount(3);
        manager.KitsSupportedBy(mgr.ManagerId).Should().HaveCount(3);
        manager.CanProposeMarkersCitation(mgr.ManagerId, kitA).Should().BeTrue();
        manager.CanProposeMarkersCitation(mgr.ManagerId, kitB).Should().BeFalse();
        manager.CanProposeNotes(mgr.ManagerId, kitB).Should().BeTrue();
        manager.CanProposeNotes(mgr.ManagerId, kitC).Should().BeFalse();
        // Manager assignment never changed ownership.
        manager.Kit(kitB)!.OwnerName.Should().Be("Person B");
        manager.MultiKit.PersonOfKit(kitB)!.DisplayName.Should().Be("Person B");
        // Kit-level assignment to wrong person is rejected.
        var act = () => manager.AssignSupport(mgr.ManagerId, ownerA.PersonId,
            KitPermission.Controlled, "x", "wrong", kitId: kitB);
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void AutoReviewQueuesProposalsIdempotentApproveHoldAudit()
    {
        var now = DateTimeOffset.Parse("2026-12-28T12:00:00Z");
        var manager = new KitManager(clock: () => now);
        var home = G(100); var match = G(101); var distant = G(102);
        var kits = new List<KitObservation>
        {
            new(home, "Home", DnaService.Ancestry, IsHomeKit: true),
            new(match, "Match", DnaService.Ancestry),
            new(distant, "Distant", DnaService.Ancestry),
        };
        manager.RegisterKit(kits[0], KitControl.Controlled);
        manager.RegisterKit(kits[1], KitControl.MatchOnly);
        manager.CreateOwner("Home Person", home, "confirmed");
        var previous = Obs(kits, [new(home, match, 100, 5)]);
        var current = Obs(kits,
            [new(home, match, 160, 8), new(home, distant, 12, 1)]);
        var completeness = new Dictionary<Guid, KitProfileCompleteness>
        {
            [match] = new(HasDnaMarkers: false, HasCitation: false,
                Picture: PictureStatus.Orange, PlacedRelationship: "2nd cousin"),
            [distant] = new(Picture: PictureStatus.Blue),
        };
        var created = manager.RunAutoReview(
            new AutoReviewInput(current, previous, Completeness: completeness));
        created.Select(i => i.Rule).Should().Contain(
            [ReviewRule.CmChanged, ReviewRule.OrangeAbnormalCm,
             ReviewRule.MissingMarkers, ReviewRule.MissingCitation,
             ReviewRule.BlueUnplaced]);
        // Match-only markers proposal is note-only, never a write proposal.
        created.Single(i => i.Rule == ReviewRule.MissingMarkers)
            .ProposedAction.Should().Contain("Match-only");
        // Idempotent re-run.
        manager.RunAutoReview(new AutoReviewInput(current, previous,
            Completeness: completeness)).Should().BeEmpty();

        var item = created.First(i => i.Rule == ReviewRule.CmChanged);
        manager.Hold(item.Id, note: "wait for shared matches");
        item.State.Should().Be(ReviewItemState.Held);
        manager.RunAutoReview(new AutoReviewInput(current, previous,
            Completeness: completeness)).Should().BeEmpty();
        item.State.Should().Be(ReviewItemState.Held);
        manager.ReleaseHold(item.Id);
        manager.Approve(item.Id);
        item.State.Should().Be(ReviewItemState.Approved);
        item.History.Should().Contain(h => h.Detail.Contains("no external site edited"));
        manager.AuditHistory.Should().NotBeEmpty();
        manager.Kit(home)!.LastReviewUtc.Should().Be(now);
    }

    [Fact]
    public void KitRegistryControlStatusImportReviewDates()
    {
        var now = DateTimeOffset.Parse("2026-12-28T12:00:00Z");
        var manager = new KitManager(clock: () => now);
        var kit = G(110);
        var managed = manager.RegisterKit(
            new(kit, "Eleanor-like", DnaService.Ancestry), KitControl.Controlled);
        manager.CreateOwner("Eleanor-like Person", kit, "confirmed");
        manager.RecordImport(kit, "Ancestry match list import");
        manager.SetStatus(kit, KitStatus.NeedsReview);
        manager.RecordReview(kit, "reviewed queue");
        managed.LastImportUtc.Should().Be(now);
        managed.LastReviewUtc.Should().Be(now);
        managed.Status.Should().Be(KitStatus.Active);
        managed.OwnerName.Should().Be("Eleanor-like Person");
        managed.History.Select(h => h.Action).Should().Contain(
            ["registered", "owner-linked", "import", "status-changed", "reviewed"]);
        // Same name, different GUID = different managed kit.
        manager.RegisterKit(new(G(111), "Eleanor-like", DnaService.MyHeritage),
            KitControl.MatchOnly);
        manager.Kits.Should().HaveCount(2);
    }
}
