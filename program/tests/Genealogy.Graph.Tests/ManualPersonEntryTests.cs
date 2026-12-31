// Manual person entry + kit access + per-kit import prompts.
// Design: person first, kits attached, access separate from
// ownership, import asks per accessible kit, never auto-imports
// others' kits. Synthetic data only.
using FluentAssertions;
using Genealogy.Dna.KitManagement;
using Genealogy.Dna.TreeBuilder;
using Genealogy.Graph.Importers;
using Genealogy.Graph.Persistence;
using Genealogy.Graph.Places;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Genealogy.Graph.Tests;

public class ManualPersonEntryTests : IDisposable
{
    private static Guid G(int n) =>
        Guid.Parse($"00000000-0000-4000-8000-{n:D12}");
    private static readonly Guid OwnKit = G(1);
    private static readonly Guid OtherKit = G(2);
    private static readonly Guid MatchKit = G(11);

    private readonly string _dir = Path.Combine(
        Path.GetTempPath(), "manual-entry-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private static (KitManager Kits, ManualPersonEntryService Entry,
        AncestryMultiKitImportService Import) Fixture()
    {
        var kits = new KitManager();
        var entry = new ManualPersonEntryService(kits);
        var import = new AncestryMultiKitImportService(kits)
            { ManualEntry = entry };
        return (kits, entry, import);
    }

    private static string MatchCsv(Guid match, int cm = 200) => string.Join("\n",
        "Match Name,GUID,Shared cM,Shared Segments",
        $"Synthetic Match,{match:D},{cm},10");

    [Fact]
    public void CreateFirstPerson_NameDatesPlaces_StandardisedVerbatimKept()
    {
        var (_, entry, _) = Fixture();
        var places = new PlaceDatabase();
        var town = places.AddLocal("Syntheticville", PlaceKind.City,
            county: "Ashford", state: "Illinois", country: "USA");
        var result = entry.CreatePerson(new ManualPersonInput(
            "Synthetic", "Firstperson", Sex: "F",
            BirthDate: "5 Dec 1960", BirthPlace: "Syntheticville, Ashford County, IL",
            Living: true, Notes: "Synthetic first person.",
            Source: "manual entry test"), places);
        var person = result.Person;
        person.IsFirstPerson.Should().BeTrue();
        person.DisplayName.Should().Be("Synthetic Firstperson");
        person.BirthDate.Should().Be("5 Dec 1960");           // verbatim
        person.BirthPlace.Should().Be("Syntheticville, Ashford County, IL");
        person.BirthPlaceGuid.Should().Be(town.Guid);          // resolved
        person.BirthPlaceStandardized
            .Should().Be("Syntheticville, Ashford, Illinois, USA");
        person.IsLiving.Should().BeTrue();
        entry.FirstPerson!.PersonId.Should().Be(person.PersonId);
        person.ToRealTreePerson().Events.Should().ContainSingle()
            .Which.Tag.Should().Be("BIRT");

        var second = entry.CreatePerson(new ManualPersonInput(
            "Synthetic", "Secondperson",
            BirthDate: "1900", DeathDate: "1980")).Person;
        second.IsFirstPerson.Should().BeFalse();
        second.IsLiving.Should().BeFalse();
    }

    [Fact]
    public void CreatePerson_Validation_NameRequired_DateOrder_LivingConflict()
    {
        var (_, entry, _) = Fixture();
        Action noName = () => entry.CreatePerson(new ManualPersonInput(""));
        noName.Should().Throw<ArgumentException>();
        Action badOrder = () => entry.CreatePerson(new ManualPersonInput(
            "Synthetic", "Badorder", BirthDate: "1980", DeathDate: "1900"));
        badOrder.Should().Throw<ArgumentException>()
            .WithMessage("*before birth*");
        Action livingDead = () => entry.CreatePerson(new ManualPersonInput(
            "Synthetic", "Conflict", DeathDate: "2001", Living: true));
        livingDead.Should().Throw<ArgumentException>()
            .WithMessage("*living*");
    }

    [Fact]
    public void AddKitForPerson_OwnerLinkedPrimary_AccessRecorded()
    {
        var (kits, entry, _) = Fixture();
        var person = entry.CreatePerson(
            new ManualPersonInput("Synthetic", "Kitowner")).Person;
        var access = entry.AddKitForPerson(person.PersonId,
            new ManualKitInput(OwnKit, "Synthetic Own Kit",
                MakePrimary: true));
        access.Access.Should().Be(KitPermission.Controlled);
        access.OwnerPersonId.Should().Be(person.PersonId);
        kits.MultiKit.PersonOfKit(OwnKit)!.PersonId.Should().Be(person.PersonId);
        kits.IsPrimary(OwnKit).Should().BeTrue();
        kits.Kit(OwnKit)!.Control.Should().Be(KitControl.Controlled);
        entry.AccessibleKits(person.PersonId).Should().ContainSingle()
            .Which.KitId.Should().Be(OwnKit);

        // Another person cannot claim the same kit.
        var other = entry.CreatePerson(
            new ManualPersonInput("Synthetic", "Claimant")).Person;
        Action claim = () => entry.AddKitForPerson(other.PersonId,
            new ManualKitInput(OwnKit, "Synthetic Own Kit"));
        claim.Should().Throw<InvalidOperationException>()
            .WithMessage("*already belongs*");
    }

    [Fact]
    public void KitAccess_SeparateFromOwnership_LevelsRecorded()
    {
        var (kits, entry, _) = Fixture();
        var accessor = entry.CreatePerson(
            new ManualPersonInput("Synthetic", "Accessor")).Person;
        var owner = entry.CreatePerson(
            new ManualPersonInput("Synthetic", "Kitowner")).Person;
        entry.AddKitForPerson(owner.PersonId,
            new ManualKitInput(OtherKit, "Synthetic Other Kit"));

        var access = entry.RecordKitAccess(accessor.PersonId, OtherKit,
            "Synthetic Other Kit", DnaService.Ancestry,
            KitPermission.NotesOnly, owner.PersonId, owner.DisplayName,
            note: "Synthetic: notes-only support.");
        access.Access.Should().Be(KitPermission.NotesOnly);
        access.OwnerPersonId.Should().Be(owner.PersonId);
        // Access did not move ownership.
        kits.MultiKit.PersonOfKit(OtherKit)!.PersonId.Should().Be(owner.PersonId);
        // Manager assignment mirrors the access level.
        var manager = kits.Managers.Single(m =>
            m.ManagerPersonId == accessor.PersonId);
        kits.EffectivePermission(manager.ManagerId, OtherKit)
            .Should().Be(KitPermission.NotesOnly);
        kits.CanProposeMarkersCitation(manager.ManagerId, OtherKit)
            .Should().BeFalse();
    }

    [Fact]
    public void ImportOffersAccessibleKits_PromptPerKit_DecisionRequired()
    {
        var (_, entry, import) = Fixture();
        var accessor = entry.CreatePerson(
            new ManualPersonInput("Synthetic", "Accessor")).Person;
        entry.AddKitForPerson(accessor.PersonId,
            new ManualKitInput(OwnKit, "Synthetic Own Kit"));
        entry.RecordKitAccess(accessor.PersonId, OtherKit,
            "Synthetic Other Kit", DnaService.Ancestry,
            KitPermission.ViewOnly, ownerName: "Synthetic Owner");

        var offers = import.OfferAccessibleKits(accessor.PersonId);
        offers.Should().HaveCount(2);
        offers.Should().OnlyContain(o => !o.IncludedInBatch);
        offers.Single(o => o.KitId == OtherKit).Access
            .Should().Be(KitPermission.ViewOnly);

        var preview = import.Preview(
        [
            new AncestryKitFileInput("own.csv", MatchCsv(MatchKit),
                OwnKit, "Synthetic Own Kit",
                OwnerName: "Synthetic Accessor"),
            new AncestryKitFileInput("other.csv", MatchCsv(MatchKit, 150),
                OtherKit, "Synthetic Other Kit",
                OwnerName: "Synthetic Owner"),
        ], accessor.PersonId);
        preview.CanConfirm.Should().BeTrue();
        preview.Prompts.Should().HaveCount(2);
        preview.Prompts.Should().OnlyContain(p => p.IncludedInBatch);

        // No decisions: confirm refuses, preview not burned.
        Action noDecision = () => import.Confirm(preview.PreviewId);
        noDecision.Should().Throw<InvalidOperationException>()
            .WithMessage("*Per-kit decision required*");

        // Import own, Later for the other person's kit: only own lands.
        var result = import.Confirm(preview.PreviewId,
            new Dictionary<Guid, KitImportDecision>
            {
                [OwnKit] = KitImportDecision.Import,
                [OtherKit] = KitImportDecision.Later,
            });
        result.Files.Should().Be(1);
        result.MatchesNew.Should().Be(1);
        import.Store.Matches.Should().ContainSingle()
            .Which.KitAId.Should().Be(OwnKit);
        entry.AccessibleKits(accessor.PersonId)
            .Single(a => a.KitId == OwnKit).LastImportUtc.Should().NotBeNull();
        entry.AccessibleKits(accessor.PersonId)
            .Single(a => a.KitId == OtherKit).LastImportUtc.Should().BeNull();
    }

    [Fact]
    public void Import_NeverAutoImportsOthersKits_NoAccessRecordBlocked()
    {
        var (_, entry, import) = Fixture();
        var accessor = entry.CreatePerson(
            new ManualPersonInput("Synthetic", "Accessor")).Person;
        entry.AddKitForPerson(accessor.PersonId,
            new ManualKitInput(OwnKit, "Synthetic Own Kit"));

        // File for a kit with NO access record: blocked at preview.
        var preview = import.Preview(
        [
            new AncestryKitFileInput("stranger.csv", MatchCsv(MatchKit),
                OtherKit, "Synthetic Stranger Kit",
                OwnerName: "Synthetic Stranger"),
        ], accessor.PersonId);
        preview.CanConfirm.Should().BeFalse();
        preview.Errors.Should().Contain(e =>
            e.Contains("never auto-imported"));
        Action confirm = () => import.Confirm(preview.PreviewId,
            new Dictionary<Guid, KitImportDecision>
                { [OwnKit] = KitImportDecision.Later });
        confirm.Should().Throw<InvalidOperationException>();
        import.Store.Matches.Should().BeEmpty();
    }

    [Fact]
    public void Persistence_ManualPeopleAndAccess_RoundTrip()
    {
        var (_, entry, _) = Fixture();
        var person = entry.CreatePerson(new ManualPersonInput(
            "Synthetic", "Firstperson", BirthDate: "5 Dec 1960",
            Living: true)).Person;
        entry.AddKitForPerson(person.PersonId,
            new ManualKitInput(OwnKit, "Synthetic Own Kit", MakePrimary: true));
        entry.RecordKitAccess(person.PersonId, OtherKit,
            "Synthetic Other Kit", DnaService.Ancestry,
            KitPermission.ViewOnly, ownerName: "Synthetic Owner");

        Directory.CreateDirectory(_dir);
        var dbPath = Path.Combine(_dir, "frex.db");
        string jsonl;
        using (var store = FrexStore.Open(dbPath))
        {
            var (people, access) = entry.Snapshot();
            store.SaveManualPeople(people, access);
            store.Status().Counts["manual_people"].Should().Be(1);
            store.Status().Counts["kit_access"].Should().Be(2);
            jsonl = store.ExportJsonl();
        }
        SqliteConnection.ClearAllPools();
        using (var reopened = FrexStore.Open(dbPath))
        {
            var (people, access) = reopened.LoadManualPeople();
            people.Should().ContainSingle()
                .Which.IsFirstPerson.Should().BeTrue();
            access.Should().HaveCount(2);
            access.Single(a => a.KitId == OtherKit).Access
                .Should().Be(KitPermission.ViewOnly);
        }
        SqliteConnection.ClearAllPools();
        using var fresh = FrexStore.Open(Path.Combine(_dir, "fresh.db"));
        fresh.ImportJsonl(jsonl).Warnings.Should().BeEmpty();
        fresh.LoadManualPeople().People.Should().ContainSingle();
        fresh.LoadManualPeople().Access.Should().HaveCount(2);
    }
}
