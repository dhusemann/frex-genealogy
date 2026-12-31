using FluentAssertions;
using Genealogy.Graph.Places;
using Xunit;

namespace Genealogy.Graph.Tests.Places;

public class PlacePropagationTests
{
    private static (PlaceDatabase Db, Place Wrong, Place Right, Place Namesake,
        List<EventPlaceUse> Uses) Fixture()
    {
        var db = new PlaceDatabase();
        // Two same-name cities in one state, far apart; county records.
        var adamsCounty = db.AddLocal("Adams", PlaceKind.County,
            state: "Illinois", country: "USA", lat: 39.98, lon: -91.40);
        var cookCounty = db.AddLocal("Cook", PlaceKind.County,
            state: "Illinois", country: "USA", lat: 41.84, lon: -87.82);
        var wrong = db.AddLocal("Springfield", PlaceKind.City,
            county: "Cook", state: "Illinois", country: "USA",
            lat: 39.78, lon: -89.65); // actually Sangamon territory
        var right = db.AddLocal("Springfield", PlaceKind.City,
            county: "Sangamon", state: "Illinois", country: "USA",
            lat: 39.78, lon: -89.65);
        var namesake = db.AddLocal("Springfield", PlaceKind.City,
            county: "Adams", state: "Illinois", country: "USA",
            lat: 40.10, lon: -91.20);
        _ = adamsCounty; _ = cookCounty;
        var uses = new List<EventPlaceUse>
        {
            new("u1", "p1", "birth", "Ann Example", 1880, wrong.Guid,
                "Springfield, Cook, Illinois, USA"),
            new("u2", "p2", "death", "Bob Example", 1901, wrong.Guid,
                "Springfield, Cook, Illinois, USA"),
            new("u3", "p3", "marriage", "Cat Example", 1895, null,
                "Springfield, Cook, Illinois, USA"),
            new("u4", "p4", "residence", "Dan Example", 1910, namesake.Guid,
                "Springfield, Adams, Illinois, USA"),
            new("u5", "p5", "birth", "Eve Example", 1875, null,
                "Quincy, Adams, Illinois, USA"),
        };
        return (db, wrong, right, namesake, uses);
    }

    [Fact]
    public void Preview_ListsExactMatchesAndVariants_DefaultsExactOnly()
    {
        var (db, _, right, _, uses) = Fixture();
        var preview = PlacePropagation.Preview(db, uses, "u1", right);
        preview.Items.Select(i => i.Use.Id).Should()
            .Contain(["u1", "u2", "u3", "u4"]).And.NotContain("u5");
        preview.Items.Single(i => i.Use.Id == "u2").Match
            .Should().Be(PropagationMatch.SamePlaceGuid);
        preview.Items.Single(i => i.Use.Id == "u4").Match
            .Should().Be(PropagationMatch.NearVariant);
        preview.Items.Single(i => i.Use.Id == "u4").DefaultSelected.Should().BeFalse();
        preview.Items.Where(i => i.Match != PropagationMatch.NearVariant)
            .Should().OnlyContain(i => i.DefaultSelected);
        preview.Items[0].Use.Id.Should().Be("u1");
    }

    [Fact]
    public void Apply_All_UpdatesExactOnly_VariantHeld()
    {
        var (db, _, right, namesake, uses) = Fixture();
        var preview = PlacePropagation.Preview(db, uses, "u1", right);
        var report = PlacePropagation.Apply(db, uses, preview,
            PropagationSelection.All);
        report.UpdatedUseIds.Should().Contain(["u1", "u2", "u3"]);
        report.HeldUseIds.Should().Contain("u4");
        report.UpdatedUses.Single(u => u.Id == "u4").PlaceGuid
            .Should().Be(namesake.Guid);
        report.UpdatedUses.Single(u => u.Id == "u2").PlaceGuid
            .Should().Be(right.Guid);
        // Original wording untouched.
        report.UpdatedUses.Single(u => u.Id == "u2").TypedPlace
            .Should().Be("Springfield, Cook, Illinois, USA");
    }

    [Fact]
    public void Apply_None_SourceOnly_PerItem_SelectsNamed()
    {
        var (db, _, right, _, uses) = Fixture();
        var preview = PlacePropagation.Preview(db, uses, "u1", right);
        var none = PlacePropagation.Apply(db, uses, preview,
            PropagationSelection.None);
        none.UpdatedUseIds.Should().Equal("u1");
        var perItem = PlacePropagation.Apply(db, uses, preview,
            PropagationSelection.PerItem, ["u4"]);
        perItem.UpdatedUseIds.Should().Contain(["u1", "u4"])
            .And.NotContain("u2");
    }

    [Fact]
    public void FieldEdit_DeclinedEventsPinnedToLegacyCopy()
    {
        var (db, wrong, _, _, uses) = Fixture();
        var edited = wrong with
        {
            Jurisdictions = [new JurisdictionPeriod("Sangamon", "Illinois", "USA")],
        };
        var preview = PlacePropagation.Preview(db, uses, "u1", edited);
        preview.IsFieldEdit.Should().BeTrue();
        var report = PlacePropagation.Apply(db, uses, preview,
            PropagationSelection.PerItem, ["u2"]);
        report.LegacyPlaceGuid.Should().NotBeNull();
        // u3 declined: legacy copy still shows old Cook chain.
        var u3 = report.UpdatedUses.Single(u => u.Id == "u3");
        u3.PlaceGuid.Should().Be(report.LegacyPlaceGuid);
        db.FormatFull(u3.PlaceGuid!.Value).Should().Contain("Cook");
        db.FormatFull(wrong.Guid).Should().Contain("Sangamon");
    }

    [Fact]
    public void Investigate_SameNameCities_And_CityCountyFarApart()
    {
        var (db, wrong, _, _, uses) = Fixture();
        var warnings = PlacePropagation.Investigate(db, uses[0], wrong);
        warnings.Select(w => w.Code).Should()
            .Contain("same-name-cities-in-state")
            .And.Contain("city-county-far-apart");
        var far = warnings.Single(w => w.Code == "city-county-far-apart");
        far.DistanceKm.Should().BeGreaterThan(160);
        far.Severity.Should().Be(PlaceWarningSeverity.Strong);
        far.Guidance.Should().Contain("wrong same-name city");
    }

    [Fact]
    public void Investigate_CountyMismatch_JurisdictionDate_CoordsFar_Address()
    {
        var db = new PlaceDatabase();
        var place = db.AddLocal("Exampletown", PlaceKind.City,
            jurisdictions:
            [
                new JurisdictionPeriod("Oldcounty", "Illinois", "USA", 1820, 1850),
                new JurisdictionPeriod("Newcounty", "Illinois", "USA", 1851, null),
            ],
            lat: 40.0, lon: -91.0);
        var use = new EventPlaceUse("u1", "p1", "birth", "Ann", 1800,
            place.Guid, "Exampletown, Othercounty, Illinois, USA",
            Address: new PlaceAddress("1 Main St", null, "00000",
                "1 Main St, Exampletown, Missouri, USA",
                PlacePrivacy.LivingPrivate, 1900, 1910),
            Latitude: 38.0, Longitude: -89.0);
        var codes = PlacePropagation.Investigate(db, use, place)
            .Select(w => w.Code).ToList();
        codes.Should().Contain("county-mismatch")
            .And.Contain("jurisdiction-not-at-date")
            .And.Contain("coordinates-far")
            .And.Contain("address-period-mismatch");
        // Private address text never leaks into warning messages.
        PlacePropagation.Investigate(db, use, place)
            .Should().OnlyContain(w => !w.Message.Contains("Main St"));
    }

    [Fact]
    public void Preview_TypedCountyContradiction_IsVariantNotExact()
    {
        var (db, _, right, _, uses) = Fixture();
        var extra = uses.Append(new EventPlaceUse("u6", "p6", "birth",
            "Fay Example", 1890, null,
            "Springfield, Adams, Illinois, USA")).ToList();
        var preview = PlacePropagation.Preview(db, extra, "u1", right);
        var item = preview.Items.Single(i => i.Use.Id == "u6");
        item.Match.Should().Be(PropagationMatch.NearVariant);
        item.DefaultSelected.Should().BeFalse();
        item.Warnings.Select(w => w.Code).Should().Contain("county-mismatch");
    }

    [Fact]
    public void DistanceKm_Sane()
    {
        PlacePropagation.DistanceKm(39.78, -89.65, 41.84, -87.82)
            .Should().BeInRange(240, 290);
        PlacePropagation.DistanceKm(40, -91, 40, -91).Should().Be(0);
    }
}
