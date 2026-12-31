using System.Text;
using FluentAssertions;
using Genealogy.Dna.KitManagement;
using Genealogy.Dna.TreeBuilder;
using Genealogy.Graph.Importers;
using Xunit;

namespace Genealogy.Graph.Tests;

public class ImportDialogTests
{
    private static Guid G(int n) => Guid.Parse($"00000000-0000-4000-8000-{n:D12}");
    private static byte[] Bytes(string s) => Encoding.UTF8.GetBytes(s);

    private static string AncestryCsv(Guid home, Guid match, string matchName = "Match One") =>
        "Match Name,Shared cM,Shared Segments,GUID,URL\n" +
        $"{matchName},229,12,{match:D},https://www.ancestry.com/dna/tests/{home:D}/match/{match:D}\n";

    [Fact]
    public void KitPreviewMutatesNothingConfirmRegistersOwnerManagerPrimary()
    {
        var manager = new KitManager();
        var service = new KitImportService(manager);
        var home = G(1); var match = G(2);
        var preview = service.Preview(Bytes(AncestryCsv(home, match)),
            "ancestry.csv", new KitImportOptions(
                Service: DnaService.Ancestry, OwnerName: "Owner One",
                ManagerName: "Manager One", Permission: KitPermission.Controlled,
                MakePrimary: true, HomeKitName: "Owner One Ancestry"));

        preview.DetectedFormat.Should().Be(KitImportFormat.AncestryMatchCsv);
        preview.CanConfirm.Should().BeTrue();
        preview.Counts.Kits.Should().Be(2);
        preview.Counts.NewKits.Should().Be(2);
        preview.Counts.Matches.Should().Be(1);
        preview.Rows.Should().ContainSingle();
        manager.Kits.Should().BeEmpty(); // preview only

        var result = service.Confirm(preview.PreviewId);
        result.KitsRegistered.Should().Be(2);
        result.MadePrimary.Should().BeTrue();
        manager.Kit(home)!.Control.Should().Be(KitControl.Controlled);
        manager.Kit(match)!.Control.Should().Be(KitControl.MatchOnly);
        manager.Kit(home)!.OwnerName.Should().Be("Owner One");
        manager.Kit(home)!.LastImportUtc.Should().NotBeNull();
        var mgr = manager.Managers.Should().ContainSingle().Subject;
        manager.EffectivePermission(mgr.ManagerId, home)
            .Should().Be(KitPermission.Controlled);
        manager.MultiKit.PersonOfKit(home)!.DisplayName.Should().Be("Owner One");
        // One-shot: confirming again is an error, not a re-import.
        service.Invoking(s => s.Confirm(preview.PreviewId))
            .Should().Throw<ArgumentException>();
    }

    [Fact]
    public void KitCancelDiscardsAndDuplicateGuidSkipOrRefreshNeverRenames()
    {
        var manager = new KitManager();
        var service = new KitImportService(manager);
        var home = G(10); var match = G(11);
        var first = service.Preview(Bytes(AncestryCsv(home, match)),
            "a.csv", new KitImportOptions(OwnerName: "Owner"));
        service.Cancel(first.PreviewId).Should().BeTrue();
        manager.Kits.Should().BeEmpty();
        service.Cancel(first.PreviewId).Should().BeFalse();

        service.Confirm(service.Preview(Bytes(AncestryCsv(home, match)),
            "a.csv", new KitImportOptions(OwnerName: "Owner")).PreviewId);
        var importedAt = manager.Kit(match)!.LastImportUtc;

        var dup = service.Preview(
            Bytes(AncestryCsv(home, match, "Renamed Match")), "a.csv",
            new KitImportOptions());
        dup.Counts.ExistingKits.Should().Be(2);
        dup.Warnings.Should().Contain(w => w.Contains("will NOT rename"));
        var skipped = service.Confirm(dup.PreviewId);
        skipped.KitsSkippedExisting.Should().Be(2);
        manager.Kit(match)!.KitName.Should().Be("Match One");
        manager.Kit(match)!.LastImportUtc.Should().Be(importedAt);

        var refresh = service.Confirm(service.Preview(
            Bytes(AncestryCsv(home, match)), "a.csv",
            new KitImportOptions(
                DuplicatePolicy: DuplicateGuidPolicy.RefreshExisting)).PreviewId);
        refresh.KitsRefreshed.Should().Be(2);
        manager.Kit(match)!.KitName.Should().Be("Match One");
    }

    [Fact]
    public void KitPreviewBlocksOwnerReassignmentAndDetectsRaw()
    {
        var manager = new KitManager();
        var service = new KitImportService(manager);
        var home = G(20); var match = G(21);
        service.Confirm(service.Preview(Bytes(AncestryCsv(home, match)),
            "a.csv", new KitImportOptions(OwnerName: "Real Owner")).PreviewId);

        var steal = service.Preview(Bytes(AncestryCsv(home, match)), "a.csv",
            new KitImportOptions(OwnerName: "Someone Else"));
        steal.CanConfirm.Should().BeFalse();
        steal.Errors.Should().Contain(e => e.Contains("already belongs"));

        var raw = service.Preview(Bytes("hello\nworld\n"), "notes.raw",
            new KitImportOptions());
        raw.DetectedFormat.Should().Be(KitImportFormat.Raw);
        raw.Counts.Kits.Should().Be(0);
        raw.Warnings.Should().Contain(w => w.Contains("inventoried only"));
        service.Confirm(raw.PreviewId).KitsRegistered.Should().Be(0);
    }

    [Fact]
    public void KitGedcomImportLinksUniqueMarkersNotDuplicates()
    {
        var manager = new KitManager();
        var service = new KitImportService(manager);
        var unique = G(30); var duplicate = G(31);
        var ged = $"""
            0 HEAD
            1 GEDC
            2 VERS 5.5.1
            0 @I1@ INDI
            1 NAME Unique /Person/
            1 EVEN
            2 TYPE DNA Markers
            2 DESC {unique:D}
            0 @I2@ INDI
            1 NAME Dup /One/
            1 EVEN
            2 TYPE DNA Markers
            2 DESC {duplicate:D}
            0 @I3@ INDI
            1 NAME Dup /Two/
            1 EVEN
            2 TYPE DNA Markers
            2 DESC {duplicate:D}
            0 TRLR
            """;
        var preview = service.Preview(Bytes(ged), "tree.ged",
            new KitImportOptions(Service: DnaService.Ancestry));
        preview.DetectedFormat.Should().Be(KitImportFormat.Gedcom);
        preview.Counts.People.Should().Be(3);
        preview.Counts.DuplicateGuidsInFile.Should().Be(1);
        var result = service.Confirm(preview.PreviewId);
        result.KitsRegistered.Should().Be(2);
        manager.MultiKit.PersonOfKit(unique)!.DisplayName
            .Should().Be("Unique Person");
        manager.MultiKit.PersonOfKit(duplicate).Should().BeNull();
    }

    private static string Gedcom(Guid marker, string extra = "") => $"""
        0 HEAD
        1 SOUR Synthetic
        1 GEDC
        2 VERS 5.5.1
        0 @I1@ INDI
        1 NAME Ancestor /Synthetic/
        1 BIRT
        2 DATE 1 JAN 1900
        1 DEAT
        2 DATE 1 JAN 1970
        0 @I2@ INDI
        1 NAME Match /Synthetic/
        1 BIRT
        2 DATE 1 JAN 1955
        1 EVEN
        2 TYPE DNA Markers
        2 DESC {marker:D}
        0 @I3@ INDI
        1 NAME Living /Person/
        1 BIRT
        2 DATE 1 JAN 1990
        0 @F1@ FAM
        1 HUSB @I1@
        1 CHIL @I2@
        1 CHIL @I3@
        {extra}
        0 TRLR
        """;

    [Fact]
    public void GedcomPreviewCountsProgressMaskingMarkerLinkOnAndOff()
    {
        var service = new GedcomImportService();
        var marker = G(40);
        var known = new[] { new KitObservation(marker, "Match Kit", DnaService.Ancestry) };

        var on = service.Preview(Bytes(Gedcom(marker)), "full.ged",
            new GedcomImportOptions(GedcomImportMode.Full, GedcomSource.Ancestry,
                MaskLiving: true, LinkDnaMarkers: true),
            currentTree: null, known);
        on.CanConfirm.Should().BeTrue();
        on.Counts.People.Should().Be(3);
        on.Counts.Families.Should().Be(1);
        on.Counts.Living.Should().Be(2);
        on.Counts.DnaMarkers.Should().Be(1);
        on.Counts.MarkersMatchingKnownKits.Should().Be(1);
        // Match Synthetic (b. 1955, no death date) is living, so the
        // marker report must respect MaskLiving too — no name leak.
        on.MarkerReport.AutoLinked.Should().ContainSingle()
            .Which.TreePersonName.Should().Be("Living");
        on.Progress.Should().NotBeEmpty();
        on.Progress[^1].Fraction.Should().Be(1);
        on.Rows.Should().Contain(r => r.Fields["name"] == "Living");
        service.Cancel(on.PreviewId).Should().BeTrue();

        var unmasked = service.Preview(Bytes(Gedcom(marker)), "full.ged",
            new GedcomImportOptions(GedcomImportMode.Full, GedcomSource.Ancestry,
                MaskLiving: false, LinkDnaMarkers: true),
            currentTree: null, known);
        unmasked.Counts.Living.Should().Be(2);
        unmasked.MarkerReport.AutoLinked.Should().ContainSingle()
            .Which.TreePersonName.Should().Be("Match Synthetic");
        service.Cancel(unmasked.PreviewId).Should().BeTrue();

        var off = service.Preview(Bytes(Gedcom(marker)), "full.ged",
            new GedcomImportOptions(LinkDnaMarkers: false),
            currentTree: null, known);
        off.MarkerReport.LinkingEnabled.Should().BeFalse();
        off.MarkerReport.AutoLinked.Should().BeEmpty();
        off.MarkerReport.Notes.Should().Contain(n => n.Contains("linking OFF"));
        var result = service.Confirm(off.PreviewId, null, known);
        result.InstalledTree.People.Should().HaveCount(3);
        result.MarkerReport.AutoLinked.Should().BeEmpty();
    }

    [Fact]
    public void GedcomSubsetOverlayPreviewAndConfirmMergeByGuidNotName()
    {
        var service = new GedcomImportService();
        var marker = G(50);
        var full = service.Confirm(service.Preview(Bytes(Gedcom(marker)),
            "full.ged", new GedcomImportOptions()).PreviewId, null);
        var subset = Gedcom(marker, """
            0 @I9@ INDI
            1 NAME Match /Synthetic/
            1 BIRT
            2 DATE 1 JAN 1955
            """);
        var preview = service.Preview(Bytes(subset), "subset.ged",
            new GedcomImportOptions(GedcomImportMode.SubsetOverlay,
                GedcomSource.FamilyTreeMaker),
            full.InstalledTree);
        preview.CanConfirm.Should().BeTrue();
        preview.OverlayPreview.Should().NotBeNull();
        // Marker person matches by DNA Markers GUID; same-name person
        // without a stable ID is added, never name-merged.
        preview.OverlayPreview!.MatchedPeople.Should().BeGreaterThanOrEqualTo(1);
        var result = service.Confirm(preview.PreviewId, full.InstalledTree);
        result.MergeReport.Should().NotBeNull();
        result.InstalledTree.People.Count
            .Should().BeGreaterThan(full.InstalledTree.People.Count);
    }

    [Fact]
    public void GedcomOverlayWithoutCurrentTreeAndNonGedcomAreBlocked()
    {
        var service = new GedcomImportService();
        var overlay = service.Preview(Bytes(Gedcom(G(60))), "subset.ged",
            new GedcomImportOptions(GedcomImportMode.SubsetOverlay,
                GedcomSource.FamilyTreeMaker));
        overlay.CanConfirm.Should().BeFalse();
        overlay.Errors.Should().Contain(e => e.Contains("full tree first"));

        var junk = service.Preview(Bytes("not a gedcom\n"), "junk.ged",
            new GedcomImportOptions());
        junk.CanConfirm.Should().BeFalse();
        junk.Errors.Should().Contain(e => e.Contains("does not look like GEDCOM"));
    }
}
