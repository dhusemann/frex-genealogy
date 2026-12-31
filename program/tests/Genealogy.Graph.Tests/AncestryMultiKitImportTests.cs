// Ancestry multi-kit import: synthetic files only, GUID-keyed,
// preview/confirm/cancel, dedupe re-import, owner/manager/permission,
// shared-match columns, blind-builder feed, FrexStore persistence.
using FluentAssertions;
using Genealogy.Dna.KitManagement;
using Genealogy.Dna.TreeBuilder;
using Genealogy.Graph.Importers;
using Genealogy.Graph.Persistence;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Genealogy.Graph.Tests;

public class AncestryMultiKitImportTests : IDisposable
{
    private static Guid G(int n) =>
        Guid.Parse($"00000000-0000-4000-8000-{n:D12}");
    private static readonly Guid HomeA = G(1);
    private static readonly Guid HomeB = G(2);
    private static readonly Guid Match1 = G(11);
    private static readonly Guid Match2 = G(12);
    private static readonly Guid Match3 = G(13);
    private static readonly Guid SameName1 = G(21);
    private static readonly Guid SameName2 = G(22);

    private readonly string _dir = Path.Combine(
        Path.GetTempPath(), "ancestry-multikit-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private static string CsvA(string match1Cm = "229") => string.Join("\n",
        "Match Name,GUID,Shared cM,Shared Segments,Longest Segment cM,Estimated Relationship,Match Side,Shared Matches",
        $"Synthetic Match One,{Match1:D},{match1Cm},12,41,2nd cousin,Paternal,{Match2:D};{Match3:D}",
        $"Synthetic Match Two,{Match2:D},210,10,38,2nd cousin,Paternal,{Match1:D}",
        $"Synthetic Match Three,{Match3:D},180,9,33,3rd cousin,Maternal,",
        // Same display name, different GUIDs: never merged.
        $"Synthetic Same Name,{SameName1:D},95,6,20,3rd cousin,,",
        $"Synthetic Same Name,{SameName2:D},88,5,18,3rd cousin,,",
        // No GUID: skipped, never keyed by name.
        "Synthetic No Guid,,50,4,15,4th cousin,,");

    private static string TsvB() => string.Join("\n",
        "Match Name\tGUID\tShared cM\tShared Segments",
        $"Synthetic Match One\t{Match1:D}\t866\t28",
        $"Synthetic Match Two\t{Match2:D}\t790\t25");

    private static (KitManager Kits, AncestryMultiKitImportService Service) Fixture()
    {
        var kits = new KitManager();
        return (kits, new AncestryMultiKitImportService(kits));
    }

    private static List<AncestryKitFileInput> Batch(string match1Cm = "229") =>
    [
        new("kit-a.csv", CsvA(match1Cm), HomeA, "Synthetic Home A",
            OwnerName: "Synthetic Owner A",
            ManagerName: "Synthetic Manager",
            Permission: KitPermission.Controlled,
            Control: KitControl.Controlled, MakePrimary: true),
        new("kit-b.tsv", TsvB(), HomeB, "Synthetic Home B",
            OwnerName: "Synthetic Owner B",
            ManagerName: "Synthetic Manager",
            Permission: KitPermission.NotesOnly),
    ];

    [Fact]
    public void Preview_MultiKitCsvTsv_CountsAndNothingImported()
    {
        var (kits, service) = Fixture();
        var preview = service.Preview(Batch());
        preview.CanConfirm.Should().BeTrue();
        preview.Files.Should().HaveCount(2);
        preview.Files[0].Delimiter.Should().Be("CSV");
        preview.Files[1].Delimiter.Should().Be("TSV");
        preview.Files[0].SkippedRows.Should().Be(1); // no-GUID row
        preview.Matches.Should().Be(7);              // 5 + 2
        preview.NewMatches.Should().Be(7);
        preview.SharedMatches.Should().Be(3);
        preview.NewSharedMatches.Should().Be(2); // m1-m2 listed both ways
        preview.Kits.Should().Be(7); // 2 home + 3 matches + 2 same-name
        // Preview mutates nothing.
        kits.Kits.Should().BeEmpty();
        service.Store.Matches.Should().BeEmpty();
    }

    [Fact]
    public void Confirm_RegistersKitsOwnerManagerPermission_NeverNameMerge()
    {
        var (kits, service) = Fixture();
        var result = service.Confirm(service.Preview(Batch()).PreviewId);
        result.HomeKitIds.Should().Equal(HomeA, HomeB);
        result.MatchesNew.Should().Be(7);
        result.SharedMatchesNew.Should().Be(2);

        // Same display name, different GUIDs: two kits, always.
        kits.Kit(SameName1).Should().NotBeNull();
        kits.Kit(SameName2).Should().NotBeNull();
        kits.Kit(SameName1)!.KitName.Should().Be(kits.Kit(SameName2)!.KitName);

        var ownerA = kits.MultiKit.PersonOfKit(HomeA)!;
        ownerA.DisplayName.Should().Be("Synthetic Owner A");
        kits.IsPrimary(HomeA).Should().BeTrue();
        kits.Kit(HomeA)!.Control.Should().Be(KitControl.Controlled);
        kits.Kit(Match1)!.Control.Should().Be(KitControl.MatchOnly);

        // One manager supports both owners' kits; manager != owner.
        var manager = kits.Managers.Should().ContainSingle().Subject;
        kits.EffectivePermission(manager.ManagerId, HomeA)
            .Should().Be(KitPermission.Controlled);
        kits.EffectivePermission(manager.ManagerId, HomeB)
            .Should().Be(KitPermission.NotesOnly);
        kits.CanProposeMarkersCitation(manager.ManagerId, HomeA).Should().BeTrue();
        kits.CanProposeMarkersCitation(manager.ManagerId, HomeB).Should().BeFalse();
        kits.MultiKit.PersonOfKit(HomeB)!.DisplayName
            .Should().Be("Synthetic Owner B");
    }

    [Fact]
    public void Cancel_DiscardsPreview_ConfirmAfterCancelFails()
    {
        var (kits, service) = Fixture();
        var preview = service.Preview(Batch());
        service.Cancel(preview.PreviewId).Should().BeTrue();
        service.Cancel(preview.PreviewId).Should().BeFalse();
        Action confirm = () => service.Confirm(preview.PreviewId);
        confirm.Should().Throw<ArgumentException>();
        kits.Kits.Should().BeEmpty();
        service.Store.Matches.Should().BeEmpty();
    }

    [Fact]
    public void Reimport_Dedupes_UnchangedThenUpdated_OlderFileHeld()
    {
        var (_, service) = Fixture();
        service.Confirm(service.Preview(Batch()).PreviewId);

        var again = service.Preview(Batch());
        again.NewMatches.Should().Be(0);
        again.UnchangedMatches.Should().Be(7);
        again.NewSharedMatches.Should().Be(0);
        var againResult = service.Confirm(again.PreviewId);
        againResult.MatchesNew.Should().Be(0);
        againResult.MatchesUnchanged.Should().Be(7);
        service.Store.Matches.Should().HaveCount(7);

        // Changed cM in a newer file updates the dated observation.
        var changed = Batch(match1Cm: "235");
        var changedResult = service.Confirm(service.Preview(changed).PreviewId);
        changedResult.MatchesUpdated.Should().Be(1);
        service.Store.Matches.Single(m =>
                m.KitAId == HomeA && m.KitBId == Match1)
            .SharedCentimorgans.Should().Be(235);

        // An older-dated file cannot overwrite the newer observation.
        var older = Batch(match1Cm: "100")
            .Select(f => f with
            {
                ObservedUtc = DateTimeOffset.UtcNow.AddDays(-30),
            }).ToList();
        var olderPreview = service.Preview(older);
        olderPreview.Warnings.Should().Contain(w => w.Contains("older"));
        service.Confirm(olderPreview.PreviewId);
        service.Store.Matches.Single(m =>
                m.KitAId == HomeA && m.KitBId == Match1)
            .SharedCentimorgans.Should().Be(235);
    }

    [Fact]
    public void Preview_Errors_UnknownHomeKit_OwnerConflict_DisagreeingFiles()
    {
        var (kits, service) = Fixture();
        var noHome = service.Preview(
        [
            new AncestryKitFileInput("mystery.csv",
                "Match Name,GUID,Shared cM\nSynthetic X," + Match1.ToString("D") + ",50"),
        ]);
        noHome.CanConfirm.Should().BeFalse();
        noHome.Errors.Should().Contain(e => e.Contains("Home kit GUID unknown"));

        service.Confirm(service.Preview(Batch()).PreviewId);
        var conflict = service.Preview(
        [
            new AncestryKitFileInput("kit-a.csv", CsvA(), HomeA,
                OwnerName: "Synthetic Someone Else"),
        ]);
        conflict.CanConfirm.Should().BeFalse();
        conflict.Errors.Should().Contain(e => e.Contains("already belongs"));

        var disagree = service.Preview(
        [
            new AncestryKitFileInput("one.csv", CsvA(), HomeB,
                OwnerName: "Synthetic Owner B",
                Permission: KitPermission.Controlled),
            new AncestryKitFileInput("two.csv", CsvA(), HomeB,
                OwnerName: "Synthetic Owner B",
                Permission: KitPermission.ViewOnly),
        ]);
        disagree.CanConfirm.Should().BeFalse();
        disagree.Errors.Should().Contain(e => e.Contains("disagree"));
        _ = kits;
    }

    [Fact]
    public void BlindFeed_ObservationsAndBuild_ProposalsOnly()
    {
        var (_, service) = Fixture();
        service.Confirm(service.Preview(Batch()).PreviewId);
        var set = service.Store.ToObservationSet();
        set.Kits.Should().HaveCount(7);
        set.Matches.Should().HaveCount(7);
        set.SharedMatches.Should().HaveCount(2);
        set.Matches.Should().OnlyContain(m => m.Service == DnaService.Ancestry);
        // Shared-match pairs are GUID pairs from the shared column.
        set.SharedMatches.Should().Contain(s =>
            (s.KitAId == Match1 && s.KitBId == Match2)
            || (s.KitAId == Match2 && s.KitBId == Match1));

        var build = service.BuildBlind(HomeA);
        build.Clusters.Should().NotBeEmpty();
        build.Placements.Should().NotBeEmpty();
    }

    [Fact]
    public void Persistence_FrexStoreRoundTrip_AndJsonl()
    {
        var (_, service) = Fixture();
        service.Confirm(service.Preview(Batch()).PreviewId);
        Directory.CreateDirectory(_dir);
        var dbPath = Path.Combine(_dir, "frex.db");
        string jsonl;
        using (var store = FrexStore.Open(dbPath))
        {
            store.SaveAncestryObservations(service.Store.Snapshot());
            store.Status().Counts["dna_kits"].Should().Be(7);
            store.Status().Counts["ancestry_match_observations"].Should().Be(7);
            store.Status().Counts["shared_match_observations"].Should().Be(2);
            jsonl = store.ExportJsonl();
        }
        SqliteConnection.ClearAllPools();
        using (var reopened = FrexStore.Open(dbPath))
        {
            var loaded = reopened.LoadAncestryObservations();
            loaded.Kits.Should().HaveCount(7);
            loaded.Matches.Should().HaveCount(7);
            loaded.SharedMatches.Should().HaveCount(2);
            var meta = loaded.Kits.Single(k => k.KitId == HomeA);
            meta.OwnerName.Should().Be("Synthetic Owner A");
            meta.ManagerName.Should().Be("Synthetic Manager");
            meta.Permission.Should().Be(nameof(KitPermission.Controlled));
        }
        SqliteConnection.ClearAllPools();

        // Canonical JSONL alone restores into a fresh store.
        var freshPath = Path.Combine(_dir, "fresh.db");
        using var fresh = FrexStore.Open(freshPath);
        var report = fresh.ImportJsonl(jsonl, "ancestry-test");
        report.Warnings.Should().BeEmpty();
        fresh.LoadAncestryObservations().Matches.Should().HaveCount(7);
        fresh.LoadAncestryObservations().Kits.Should().HaveCount(7);
    }

    [Fact]
    public void PreviewFiles_PointAtFilesOnDisk()
    {
        Directory.CreateDirectory(_dir);
        var a = Path.Combine(_dir, $"Test {HomeA:D}.csv");
        var b = Path.Combine(_dir, "kit-b.tsv");
        File.WriteAllText(a, CsvA());
        File.WriteAllText(b, TsvB());
        var (_, service) = Fixture();
        // Home GUID for file A comes from the "Test <guid>" filename.
        var preview = service.PreviewFiles(
        [
            (a, new AncestryKitFileInput("", "", OwnerName: "Synthetic Owner A")),
            (b, new AncestryKitFileInput("", "", HomeB,
                OwnerName: "Synthetic Owner B")),
        ]);
        preview.CanConfirm.Should().BeTrue();
        preview.Files[0].HomeKitId.Should().Be(HomeA);
        service.Confirm(preview.PreviewId).MatchesNew.Should().Be(7);
    }
}
