using FluentAssertions;
using Genealogy.Graph.Places;
using Xunit;

namespace Genealogy.Graph.Tests.Places;

public class GeocodingTests
{
    private const string GeoNamesQuincy =
        "4887398\tQuincy\tQuincy\t\t39.9356\t-91.4099\tP\tPPL\tUS\t\tIL\t001\t\t\t40633\t\t\tAmerica/Chicago\t2024-01-01\n";

    [Fact]
    public void BulkGeocode_PreviewApprove_AssertionRecorded()
    {
        var db = new PlaceDatabase();
        var quincy = db.AddLocal("Quincy", PlaceKind.City, "Adams", "Illinois", "USA");
        var provider = new GeoNamesGeocodeProvider(new StringReader(GeoNamesQuincy),
            new Dictionary<string, string> { ["US.IL"] = "Illinois" },
            new Dictionary<string, string> { ["US.IL.001"] = "Adams" });
        var preview = Geocoding.Preview(db, provider);
        preview.Candidates.Should().ContainSingle(c => c.PlaceGuid == quincy.Guid);
        // Unapproved: nothing applied.
        Geocoding.Apply(db, preview, new HashSet<Guid>()).Applied.Should().Be(0);
        db.ByGuid(quincy.Guid)!.Latitude.Should().BeNull();
        // Approved: coordinates + assertion with source/date/precision.
        var report = Geocoding.Apply(db, preview,
            new HashSet<Guid> { quincy.Guid }, assertedBy: "tester");
        report.Applied.Should().Be(1);
        var after = db.ByGuid(quincy.Guid)!;
        after.Latitude.Should().BeApproximately(39.9356, 1e-9);
        after.Coordinates.Should().ContainSingle(c =>
            c.Precision == CoordinatePrecision.Place
            && c.Provider!.Contains("GeoNames")
            && c.AssertedAt != null && c.AssertedBy == "tester");
    }

    [Fact]
    public void BulkGeocode_NoSilentOverwrite()
    {
        var db = new PlaceDatabase();
        var quincy = db.AddLocal("Quincy", PlaceKind.City, "Adams", "Illinois", "USA",
            lat: 1.0, lon: 2.0);
        var provider = new GeoNamesGeocodeProvider(new StringReader(GeoNamesQuincy));
        var preview = Geocoding.Preview(db, provider, includeExisting: true);
        preview.Candidates.Should().ContainSingle(c => c.WouldOverwrite);
        // Approved but overwrite not approved: held.
        var held = Geocoding.Apply(db, preview, new HashSet<Guid> { quincy.Guid });
        held.HeldOverwrite.Should().Be(1);
        db.ByGuid(quincy.Guid)!.Latitude.Should().Be(1.0);
        // Overwrite explicitly approved for this GUID: applied.
        var done = Geocoding.Apply(db, preview,
            new HashSet<Guid> { quincy.Guid }, new HashSet<Guid> { quincy.Guid });
        done.Applied.Should().Be(1);
        db.ByGuid(quincy.Guid)!.Latitude.Should().BeApproximately(39.9356, 1e-9);
    }

    [Fact]
    public void Geocode_PrivatePlace_AddressNeverQuery_CoordsMaskedExport()
    {
        var db = new PlaceDatabase();
        var home = db.AddLocal("Quincy", PlaceKind.City, "Adams", "Illinois", "USA",
            address: new PlaceAddress("1 Private Lane"),
            privacy: PlacePrivacy.LivingPrivate);
        var provider = new GeoNamesGeocodeProvider(new StringReader(GeoNamesQuincy));
        var preview = Geocoding.Preview(db, provider);
        preview.Candidates.Should().ContainSingle(c => c.PrivatePlace);
        Geocoding.Apply(db, preview, new HashSet<Guid> { home.Guid });
        var exported = FrexPlaces.ExportJsonl(db, FrexPlaceScope.Full);
        exported.Should().NotContain("1 Private Lane");
        exported.Should().NotContain("39.9356");
        db.ByGuid(home.Guid)!.DisplayCoordinates().Lat.Should().BeNull();
        db.ByGuid(home.Guid)!.DisplayCoordinates(releasePrivate: true).Lat
            .Should().BeApproximately(39.9356, 1e-9);
    }
}
