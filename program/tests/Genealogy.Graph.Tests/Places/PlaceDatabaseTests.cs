using FluentAssertions;
using Genealogy.Graph.Places;
using Genealogy.Graph.Workbench;
using Xunit;

namespace Genealogy.Graph.Tests.Places;

public class PlaceDatabaseTests
{
    private const string GeoNamesQuincy =
        "4887398\tQuincy\tQuincy\tKeokuk Junction\t39.9356\t-91.4099\tP\tPPL\tUS\t\tIL\t001\t\t\t40633\t\t\tAmerica/Chicago\t2024-01-01\n";

    private static PlaceDatabase WithQuincy()
    {
        var db = new PlaceDatabase();
        db.ImportReference("GeoNames", PlaceImporters.ParseGeoNames(
            new StringReader(GeoNamesQuincy),
            new Dictionary<string,string> { ["US.IL"] = "Illinois" }, new Dictionary<string,string> { ["US.IL.001"] = "Adams" }));
        return db;
    }

    [Fact]
    public void GeoNamesImport_FormatsCityCountyStateCountry()
    {
        var db = WithQuincy();
        var q = db.ByExternalRef(ExternalPlaceSystem.GeoNames, "4887398")!;
        q.Format().Should().Be("Quincy, Adams, Illinois, USA");
        q.Names.Select(n => n.Name).Should().Contain("Keokuk Junction");
    }

    [Fact]
    public void Reimport_UpdatesReference_KeepsGuidAndLocalOverlay()
    {
        var db = WithQuincy();
        var before = db.ByExternalRef(ExternalPlaceSystem.GeoNames, "4887398")!;
        db.AddLocalName(before.Guid, new PlaceName("Quincy (local note)", Source: "Project author"));
        db.AddCrossRef(before.Guid, new ExternalPlaceRef(ExternalPlaceSystem.FamilySearch, "fs-1"));
        var report = db.ImportReference("GeoNames v2", PlaceImporters.ParseGeoNames(
            new StringReader(GeoNamesQuincy.Replace("40633", "41000")),
            new Dictionary<string,string> { ["US.IL"] = "Illinois" }, new Dictionary<string,string> { ["US.IL.001"] = "Adams" }));
        report.Updated.Should().Be(1);
        var after = db.ByExternalRef(ExternalPlaceSystem.GeoNames, "4887398")!;
        after.Guid.Should().Be(before.Guid);
        after.Names.Select(n => n.Name).Should().Contain("Quincy (local note)");
        after.Refs.Should().Contain(r => r.System == ExternalPlaceSystem.FamilySearch);
    }

    [Fact]
    public void LocalPlace_NeverOverwrittenByUpstream()
    {
        var db = new PlaceDatabase();
        var local = db.AddLocal("Quincy", PlaceKind.City, "Adams", "Illinois", "USA",
            source: "Project author", refs: [new ExternalPlaceRef(ExternalPlaceSystem.GeoNames, "4887398")]);
        var report = db.ImportReference("GeoNames", PlaceImporters.ParseGeoNames(
            new StringReader(GeoNamesQuincy)));
        report.Skipped.Should().Be(1);
        db.ByGuid(local.Guid)!.Layer.Should().Be(PlaceLayer.Local);
        db.ByGuid(local.Guid)!.Source.Should().Be("Project author");
    }

    [Fact]
    public void HistoricalNameAndJurisdiction_AsOfYear()
    {
        var db = new PlaceDatabase();
        var golden = db.AddLocal("Golden", PlaceKind.Town, jurisdictions:
        [
            new JurisdictionPeriod("Adams", "Illinois", "USA", 1881, null, "renamed"),
            new JurisdictionPeriod("Adams", "Illinois Territory", "USA", null, 1818, "pre-statehood"),
        ], names: [new PlaceName("Keokuk Junction", null, 1880, Source: "former name")]);
        golden.Format(1870).Should().Be("Keokuk Junction, Adams, Illinois, USA");
        golden.Format(1900).Should().Be("Golden, Adams, Illinois, USA");
        golden.Format(1810).Should().Contain("Illinois Territory");
        db.Search("Keokuk").Should().Contain(p => p.Guid == golden.Guid);
    }

    [Fact]
    public void Standardize_TypedWithCountyAndAbbreviation()
    {
        var db = WithQuincy();
        var hit = db.Standardize("Quincy, Adams County, IL");
        hit.Should().NotBeNull();
        hit!.Value.Standardized.Should().Be("Quincy, Adams, Illinois, USA");
    }

    [Fact]
    public void GnisImport_CemeteryKindAndCounty()
    {
        var gnis = "FEATURE_ID|FEATURE_NAME|FEATURE_CLASS|STATE_ALPHA|COUNTY_NAME|PRIM_LAT_DEC|PRIM_LONG_DEC\n" +
                   "12345|Mount Hope Cemetery|Cemetery|MO|Cedar|37.08|-94.51\n";
        var rows = PlaceImporters.ParseGnis(new StringReader(gnis));
        rows.Should().ContainSingle();
        rows[0].Kind.Should().Be(PlaceKind.Cemetery);
        rows[0].Format().Should().Be("Mount Hope Cemetery, Cedar, MO, USA");
        rows[0].Refs[0].System.Should().Be(ExternalPlaceSystem.Gnis);
    }

    [Fact]
    public void CrossRefs_GettyAndFamilySearch_UnresolvedNotGuessed()
    {
        var db = WithQuincy();
        var csv = "place,system,external_id\nQuincy,GettyTgn,7012345\nQuincy,FamilySearch,fs-9\nNowhere,GettyTgn,1\n";
        var (applied, unresolved) = PlaceImporters.ApplyCrossRefs(db, new StringReader(csv));
        applied.Should().Be(2);
        unresolved.Should().ContainSingle();
        db.ByExternalRef(ExternalPlaceSystem.GettyTgn, "7012345").Should().NotBeNull();
    }

    [Fact]
    public void FanAndCemetery_UsePlaceGuid()
    {
        var db = PlaceDemo.Build();
        var cemetery = db.Search("Demo Cemetery")[0];
        var register = new CemeteryRegister();
        register.Add(new Burial("a", "A", "Demo Cemetery", "1", "2", 3, null, null, null, 1900)
            { CemeteryPlaceGuid = cemetery.Guid });
        register.Add(new Burial("b", "B", "Renamed Cemetery", "1", "2", 4, null, null, null, 1901)
            { CemeteryPlaceGuid = cemetery.Guid });
        var links = register.ToFanLinks("a").ToList();
        links.Should().ContainSingle();
        links[0].PlaceGuid.Should().Be(cemetery.Guid);
        var fan = new FanCluster();
        fan.AddRange(links);
        fan.Cluster("a", placeGuid: cemetery.Guid).Should().ContainSingle();
        fan.Cluster("a", placeGuid: Guid.NewGuid()).Should().BeEmpty();
    }

    [Fact]
    public void Frex_LocalOnlyExport_ExcludesReference_KeepsUpstreamIdsAndLicense()
    {
        var db = PlaceDemo.Build();
        var localOnly = FrexPlaces.ExportJsonl(db, FrexPlaceScope.LocalOnly, "Project author");
        localOnly.Should().Contain("Demo Cemetery");
        localOnly.Should().NotContain("\"name\":\"Quincy\"");
        var full = FrexPlaces.ExportJsonl(db, FrexPlaceScope.Full);
        full.Should().Contain("GeoNames").And.Contain("CC BY 4.0")
            .And.Contain("FamilySearch").And.Contain("GettyTgn");
    }

    [Fact]
    public void Frex_RoundTrip_NewPlacesImportedWithSameGuids()
    {
        var source = PlaceDemo.Build();
        var jsonl = FrexPlaces.ExportJsonl(source, FrexPlaceScope.Full);
        var target = new PlaceDatabase();
        var preview = FrexPlaces.PreviewImport(target, jsonl);
        preview.CountOf(FrexPlaceAction.New).Should().Be(source.Count);
        var report = FrexPlaces.ApplyImport(target, preview);
        report.Added.Should().Be(source.Count);
        target.All.Select(p => p.Guid).Should().BeEquivalentTo(source.All.Select(p => p.Guid));
        target.Standardize("Quincy, Adams County, IL")!.Value.Standardized
            .Should().Be("Quincy, Adams, Illinois, USA");
    }

    [Fact]
    public void Frex_ConflictLocal_HeldWithoutApproval_AppliedWithApproval()
    {
        var db = new PlaceDatabase();
        var local = db.AddLocal("Golden", PlaceKind.Town, "Adams", "Illinois", "USA",
            source: "project author local");
        var other = new PlaceDatabase();
        other.AddLocal("Golden (theirs)", PlaceKind.Town, "Adams", "Illinois", "USA",
            source: "other researcher", guid: local.Guid);
        var preview = FrexPlaces.PreviewImport(db,
            FrexPlaces.ExportJsonl(other, FrexPlaceScope.LocalOnly));
        preview.CountOf(FrexPlaceAction.ConflictLocal).Should().Be(1);

        var held = FrexPlaces.ApplyImport(db, preview);
        held.ConflictsHeld.Should().Be(1);
        db.ByGuid(local.Guid)!.Name.Should().Be("Golden"); // never overwritten

        var approved = FrexPlaces.ApplyImport(db, preview,
            new HashSet<Guid> { local.Guid });
        approved.Updated.Should().Be(1);
        db.ByGuid(local.Guid)!.Name.Should().Be("Golden (theirs)");
    }

    [Fact]
    public void Frex_Tombstone_Propagates_AndBlocksResurrection()
    {
        var source = PlaceDemo.Build();
        var cemetery = source.Search("Demo Cemetery")[0];
        source.Delete(cemetery.Guid, "duplicate of GNIS row", "Project author");
        var jsonl = FrexPlaces.ExportJsonl(source, FrexPlaceScope.Full);
        jsonl.Should().Contain("tombstone");

        var target = PlaceDemo.Build(); // has same-named local, different GUID
        var preview = FrexPlaces.PreviewImport(target, jsonl);
        preview.CountOf(FrexPlaceAction.Tombstone).Should().Be(1);
        FrexPlaces.ApplyImport(target, preview);
        target.IsTombstoned(cemetery.Guid).Should().BeTrue();

        // Re-importing the place record must not resurrect it.
        var zombie = new PlaceDatabase();
        zombie.AddLocal("Demo Cemetery", PlaceKind.Cemetery, guid: cemetery.Guid);
        var preview2 = FrexPlaces.PreviewImport(target,
            FrexPlaces.ExportJsonl(zombie, FrexPlaceScope.LocalOnly));
        preview2.CountOf(FrexPlaceAction.SkipTombstoned).Should().Be(1);
        FrexPlaces.ApplyImport(target, preview2);
        target.ByGuid(cemetery.Guid).Should().BeNull();
    }

    [Fact]
    public void Frex_TombstoneAgainstLocal_IsConflictNotSilentDelete()
    {
        var db = new PlaceDatabase();
        var local = db.AddLocal("Family Farm", PlaceKind.Farm, "Adams", "Illinois", "USA");
        var other = new PlaceDatabase();
        other.AddLocal("Family Farm", PlaceKind.Farm, guid: local.Guid);
        other.Delete(local.Guid, "wrong county");
        var preview = FrexPlaces.PreviewImport(db,
            FrexPlaces.ExportJsonl(other, FrexPlaceScope.LocalOnly));
        preview.CountOf(FrexPlaceAction.ConflictLocal).Should().Be(1);
        FrexPlaces.ApplyImport(db, preview);
        db.ByGuid(local.Guid).Should().NotBeNull(); // held
    }
}
