using FluentAssertions;
using Genealogy.Graph.Persistence;
using Genealogy.Graph.Places;
using Genealogy.Graph.Workbench;
using Xunit;

namespace Genealogy.Graph.Tests.Places;

public class PlaceContainerBulkTests
{
    private static (PlaceDatabase Db, Place Cemetery, Place Plot) Cemetery()
    {
        var db = new PlaceDatabase();
        var cemetery = db.AddLocal("Demo Cemetery", PlaceKind.Cemetery,
            "Cedar", "Missouri", "USA",
            address: new PlaceAddress("100 Demo Road", PostalCode: "00000",
                Original: "100 Demo Rd", Privacy: PlacePrivacy.Public),
            originalWording: "Demo Cemetery, Cedar Co., Mo.",
            media: [new PlaceMediaRef(PlaceMediaKind.Survey, "survey.pdf", "Survey")]);
        var section = db.AddLocal("Section B", PlaceKind.Section, parentPlaceGuid: cemetery.Guid);
        var lot = db.AddLocal("Lot 12", PlaceKind.Lot, parentPlaceGuid: section.Guid);
        var plot = db.AddLocal("Plot 1", PlaceKind.Plot, parentPlaceGuid: lot.Guid);
        db.AddLocal("Plot 2", PlaceKind.Plot, parentPlaceGuid: lot.Guid);
        return (db, cemetery, plot);
    }

    [Fact]
    public void ContainerPath_FormatFull_AndOpen()
    {
        var (db, cemetery, plot) = Cemetery();
        db.ContainerPath(plot.Guid).Select(p => p.Name)
            .Should().Equal("Demo Cemetery", "Section B", "Lot 12");
        db.FormatFull(plot.Guid).Should().Be(
            "Demo Cemetery > Section B > Lot 12 > Plot 1, Cedar, Missouri, USA");
        var view = db.Open(cemetery.Guid)!;
        view.Children.Should().ContainSingle(p => p.Name == "Section B");
        view.Descendants.Should().HaveCount(4);
        view.Media.Should().ContainSingle(m => m.Kind == PlaceMediaKind.Survey);
        db.ValidateContainers().Should().BeEmpty();
        // Person-card link opens the plot's container view.
        var link = new PersonPlaceLink("person-1", plot.Guid, "burial");
        db.OpenLink(link)!.Path.Should().HaveCount(3);
    }

    [Fact]
    public void Address_SeparateFromChain_PrivateMaskedAndRedactedInExport()
    {
        var db = new PlaceDatabase();
        var home = db.AddLocal("Example Town", PlaceKind.Town, "Adams", "Illinois", "USA",
            address: new PlaceAddress("1 Private Lane", PostalCode: "00000"),
            originalWording: "1 Private Ln, Example Town, Adams Co., Ill.",
            privacy: PlacePrivacy.LivingPrivate);
        home.Format().Should().Be("Example Town, Adams, Illinois, USA");
        home.Address!.Display().Should().BeNull();
        home.Address.Display(releasePrivate: true).Should().Contain("1 Private Lane");
        var exported = FrexPlaces.ExportJsonl(db, FrexPlaceScope.Full);
        exported.Should().NotContain("1 Private Lane");
        exported.Should().Contain("redacted");
        FrexPlaces.ExportJsonl(db, FrexPlaceScope.Full, includePrivateAddresses: true)
            .Should().Contain("1 Private Lane");
    }

    [Fact]
    public void ContainerAndAddress_RoundTripFrexJsonlAndStore()
    {
        var (db, cemetery, plot) = Cemetery();
        var jsonl = FrexPlaces.ExportJsonl(db, FrexPlaceScope.Full);
        var fresh = new PlaceDatabase();
        var report = FrexPlaces.ApplyImport(fresh, FrexPlaces.PreviewImport(fresh, jsonl));
        report.Added.Should().Be(5);
        fresh.FormatFull(plot.Guid).Should().Contain("Section B > Lot 12 > Plot 1");
        fresh.ByGuid(cemetery.Guid)!.Address!.Street.Should().Be("100 Demo Road");
        fresh.ByGuid(cemetery.Guid)!.Media.Should().ContainSingle();

        var path = Path.Combine(Path.GetTempPath(), $"frex-places-{Guid.NewGuid():N}.db");
        try
        {
            using (var store = FrexStore.Open(path)) store.SavePlaces(db);
            using var reopened = FrexStore.Open(path);
            var loaded = reopened.LoadPlaces();
            loaded.FormatFull(plot.Guid).Should().Contain("Plot 1");
            loaded.ByGuid(cemetery.Guid)!.OriginalWording.Should().Contain("Cedar Co.");
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Bulk_PagedSearch_DedupeMergePreview_BatchStandardize_Tree()
    {
        var (db, cemetery, _) = Cemetery();
        var dupe = db.AddLocal("Demo Cemetery", PlaceKind.Cemetery,
            "Cedar", "Missouri", "USA");
        db.AddLocal("Quincy", PlaceKind.City, "Adams", "Illinois", "USA");
        for (var i = 0; i < 150; i++)
            db.AddLocal($"Town {i:D3}", PlaceKind.Town, "Adams", "Illinois", "USA");

        var page = PlaceBulk.SearchPaged(db, "Town", skip: 100, take: 100);
        page.Total.Should().Be(150);
        page.Items.Should().HaveCount(50);
        page.HasMore.Should().BeFalse();

        var candidates = PlaceBulk.DedupeCandidates(db);
        candidates.Should().Contain(c =>
            (c.A.Guid == cemetery.Guid && c.B.Guid == dupe.Guid)
            || (c.B.Guid == cemetery.Guid && c.A.Guid == dupe.Guid));
        var preview = PlaceBulk.PreviewMerge(db, cemetery.Guid, dupe.Guid)!;
        preview.ChildrenReparented.Should().Be(0);
        PlaceBulk.ApplyMerge(db, cemetery.Guid, dupe.Guid).Should().BeTrue();
        db.ByGuid(dupe.Guid).Should().BeNull();
        db.IsTombstoned(dupe.Guid).Should().BeTrue();

        var batch = PlaceBulk.BatchStandardize(db,
            ["Quincy, Adams County, IL", "Nowhere, ZZ"]);
        batch[0].Resolved.Should().BeTrue();
        batch[0].Standardized.Should().Be("Quincy, Adams, Illinois, USA");
        batch[1].Resolved.Should().BeFalse();

        var tree = PlaceBulk.ContainerTree(db, cemetery.Guid);
        tree.Select(r => r.Depth).Should().Equal(0, 1, 2, 3, 3);
    }

    [Fact]
    public void Burial_PlotGuid_AdjacencyAndContainer()
    {
        var (db, cemetery, plot) = Cemetery();
        var register = new CemeteryRegister();
        register.Add(new Burial("a", "A", "Demo Cemetery", "B", "12", 1, "MON-1", null, null, 1901)
            { CemeteryPlaceGuid = cemetery.Guid, PlotPlaceGuid = plot.Guid });
        register.Add(new Burial("b", "B", "Renamed Cemetery", "B", "12", 2, "MON-1", null, null, 1905)
            { CemeteryPlaceGuid = cemetery.Guid });
        register.Adjacency("a").Should().ContainSingle(x => x.B.PersonId == "b");
        register.InContainer(cemetery.Guid,
                g => db.Descendants(g).Select(p => p.Guid).ToList())
            .Should().HaveCount(2);
    }

    [Fact]
    public void ValidateContainers_MissingParentAndCycle()
    {
        var db = new PlaceDatabase();
        var orphan = db.AddLocal("Orphan Plot", PlaceKind.Plot,
            parentPlaceGuid: Guid.NewGuid());
        db.ValidateContainers().Should().Contain(i => i.Contains("missing"));
        var a = db.AddLocal("A", PlaceKind.Section);
        var b = db.AddLocal("B", PlaceKind.Lot, parentPlaceGuid: a.Guid);
        db.SetParent(a.Guid, b.Guid);
        db.ValidateContainers().Should().Contain(i => i.Contains("cycle"));
        _ = orphan;
    }
}
