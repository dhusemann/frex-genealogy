// Scale tests over the deterministic 300-person synthetic location
// dataset (see SyntheticLocationDataset). Counts are asserted exact
// so a generator change that silently shrinks the traps fails here.
using FluentAssertions;
using Genealogy.Graph.Places;
using Xunit;

namespace Genealogy.Graph.Tests.Places;

public class SyntheticLocationDatasetTests
{
    private sealed class RowProvider(IReadOnlyList<Place> rows) : IGeocodeProvider
    {
        public string Name => "synthetic offline rows";
        public IEnumerable<Place> Rows => rows;
    }

    [Fact]
    public void Dataset_Counts_300Persons_PlacesUsesLinks()
    {
        var d = SyntheticLocationDataset.Build();
        d.Persons.Should().HaveCount(300);
        d.Persons.Should().OnlyContain(p => p.Name.StartsWith("Synthetic "));
        d.Persons.Count(p => p.Living).Should().Be(30);
        d.Persons.Select(p => p.Id).Should().OnlyHaveUniqueItems();
        d.Db.Count.Should().Be(SyntheticLocationDataset.PlaceCount);
        d.Uses.Should().HaveCount(SyntheticLocationDataset.UseCount);
        d.Links.Should().HaveCount(SyntheticLocationDataset.LinkCount);
        d.Cities.Should().HaveCount(60);
        d.Counties.Should().HaveCount(30);
        d.Cemeteries.Should().HaveCount(10);
        d.Plots.Should().HaveCount(120);
        d.HistoricalCities.Should().HaveCount(20);
        d.FarCountyCities.Should().HaveCount(6);
        d.NoCoordinateCities.Should().HaveCount(15);
        d.PrivateResidences.Should().HaveCount(30);
        d.DuplicatePairs.Should().HaveCount(12);
        d.GeocodeRows.Should().HaveCount(20);
        // Every link resolves to a real place GUID.
        d.Links.Should().OnlyContain(l => d.Db.ByGuid(l.PlaceGuid) != null);
    }

    [Fact]
    public void Dataset_Deterministic_TwoBuildsIdentical()
    {
        var a = SyntheticLocationDataset.Build();
        var b = SyntheticLocationDataset.Build();
        a.Db.All.Select(p => p.Guid).OrderBy(g => g)
            .Should().Equal(b.Db.All.Select(p => p.Guid).OrderBy(g => g));
        a.Persons.Select(p => p.Name).Should().Equal(b.Persons.Select(p => p.Name));
        a.Uses.Select(u => u.TypedPlace).Should().Equal(b.Uses.Select(u => u.TypedPlace));
    }

    [Fact]
    public void Search_SameNameCitiesAcrossStates_AndHistoricalNames()
    {
        var d = SyntheticLocationDataset.Build();
        var springfields = d.Db.Search("Springfield", limit: 100)
            .Where(p => p.Kind == PlaceKind.City).ToList();
        springfields.Count.Should().BeGreaterThanOrEqualTo(8); // 6 states + duplicates
        springfields.Select(p => p.JurisdictionAsOf(null)!.State)
            .Distinct().Should().HaveCount(6);
        // Historical name is searchable and resolves to its cities.
        d.Db.Search("Old Springfield", limit: 100)
            .Select(p => p.Name).Should().OnlyContain(n => n == "Springfield");
        d.Db.Search("Old Springfield", limit: 100).Should().HaveCount(2);
        // Local places rank ahead: every hit here is local overlay.
        springfields.Should().OnlyContain(p => p.Layer == PlaceLayer.Local);
    }

    [Fact]
    public void Standardize_TypedVariantsResolveToRightSameNameCity()
    {
        var d = SyntheticLocationDataset.Build();
        d.Db.Standardize("Springfield, Ashford County, IL")!.Value.Place.Guid
            .Should().Be(d.PropagationSourceCity.Guid);
        d.Db.Standardize("Springfield, Ashford County, IL")!.Value.Standardized
            .Should().Be("Springfield, Ashford, Illinois, USA");
        // Same city name, different state chain picks that state's record.
        var texas = d.Cities.Single(c => c.Name == "Springfield"
            && c.JurisdictionAsOf(null)!.State == "Texas");
        d.Db.Standardize("Springfield, Ashford, Texas, USA")!.Value.Place.Guid
            .Should().Be(texas.Guid);
        d.Db.Standardize("Nonexistentville, Ashford, Illinois, USA")
            .Should().BeNull();
    }

    [Fact]
    public void BatchStandardize_AndPagedSearch_AtScale()
    {
        var d = SyntheticLocationDataset.Build();
        var typed = d.Uses.Where(u => u.Role == "birth")
            .Select(u => u.TypedPlace!).ToList();
        typed.Should().HaveCount(300);
        var batch = PlaceBulk.BatchStandardize(d.Db, typed);
        batch.Count(b => b.Resolved).Should().BeGreaterThanOrEqualTo(290);

        var page1 = PlaceBulk.SearchPaged(d.Db, null, skip: 0, take: 100);
        page1.Total.Should().Be(SyntheticLocationDataset.PlaceCount);
        page1.Items.Should().HaveCount(100);
        page1.HasMore.Should().BeTrue();
        var last = PlaceBulk.SearchPaged(d.Db, null, skip: 300, take: 100);
        last.Items.Should().HaveCount(76);
        last.HasMore.Should().BeFalse();
        page1.Items.Select(p => p.Guid)
            .Should().NotIntersectWith(last.Items.Select(p => p.Guid));
    }

    [Fact]
    public void Investigate_FarCountyAndSameNameWarnings_AtScale()
    {
        var d = SyntheticLocationDataset.Build();
        foreach (var city in d.FarCountyCities)
        {
            var use = new EventPlaceUse("probe", "syn-person-001", "birth",
                Year: 1900, PlaceGuid: city.Guid, TypedPlace: city.Format(1900));
            var warnings = PlacePropagation.Investigate(d.Db, use, city);
            var far = warnings.Single(w => w.Code == "city-county-far-apart");
            far.Severity.Should().Be(PlaceWarningSeverity.Strong);
            far.DistanceKm.Should().BeGreaterThan(160);
            // Same-name-in-state only where a duplicate record exists
            // (Illinois/Missouri); other states have one Greenville each.
            if (city.JurisdictionAsOf(null)!.State is "Illinois" or "Missouri")
                warnings.Select(w => w.Code)
                    .Should().Contain("same-name-cities-in-state");
        }
        // Across all 900 uses, guidance fires often but never crashes.
        var allCodes = d.Uses
            .Where(u => u.PlaceGuid is { } g && d.Db.ByGuid(g) != null)
            .SelectMany(u => PlacePropagation.Investigate(
                d.Db, u, d.Db.ByGuid(u.PlaceGuid!.Value)!))
            .Select(w => w.Code).ToList();
        allCodes.Count(c => c == "same-name-cities-in-state")
            .Should().BeGreaterThan(50);
    }

    [Fact]
    public void Investigate_HistoricalJurisdictionAndName_AsOfYear()
    {
        var d = SyntheticLocationDataset.Build();
        var city = d.HistoricalCities[0]; // Springfield, Illinois
        city.Format(1820).Should().Be("Old Springfield, Birchwood, Illinois, USA");
        city.Format(1900).Should().Be("Springfield, Ashford, Illinois, USA");
        city.Format().Should().Be("Springfield, Ashford, Illinois, USA");

        var early = new EventPlaceUse("probe", "syn-person-001", "birth",
            Year: 1750, PlaceGuid: city.Guid,
            TypedPlace: "Springfield, Ashford, Illinois, USA");
        PlacePropagation.Investigate(d.Db, early, city)
            .Select(w => w.Code).Should().Contain("jurisdiction-not-at-date");
        var inPeriod = early with { Year = 1820 };
        PlacePropagation.Investigate(d.Db, inPeriod, city)
            .Select(w => w.Code).Should().Contain("historical-name-at-date");
    }

    [Fact]
    public void ContainerOpen_CemeterySectionLotPlot_WithSurvey()
    {
        var d = SyntheticLocationDataset.Build();
        d.Db.ValidateContainers().Should().BeEmpty();

        var cemetery = d.Db.Open(d.FirstCemetery.Guid)!;
        cemetery.Children.Should().HaveCount(3);        // sections
        cemetery.Descendants.Should().HaveCount(21);    // 3 + 6 lots + 12 plots
        cemetery.Media.Select(m => m.Kind)
            .Should().Contain(PlaceMediaKind.Survey)
            .And.NotContain(PlaceMediaKind.Photo);      // private photo masked
        d.Db.Open(d.FirstCemetery.Guid, releasePrivate: true)!.Media
            .Should().HaveCount(2);

        var plot = d.Db.Open(d.FirstPlot.Guid)!;
        plot.Path.Select(p => p.Kind).Should().Equal(
            PlaceKind.Cemetery, PlaceKind.Section, PlaceKind.Lot);
        d.Db.FormatFull(d.FirstPlot.Guid).Should()
            .StartWith("Synthetic Cemetery 01 > Section A > Lot 1 > Plot 1, ");

        // Person-card burial link opens the same container.
        var burial = d.Links.First(l => l.Role == "burial");
        d.Db.OpenLink(burial)!.Place.Kind.Should().Be(PlaceKind.Plot);
        var tree = PlaceBulk.ContainerTree(d.Db, d.FirstCemetery.Guid);
        tree.Should().HaveCount(22); // cemetery + 21 descendants
        tree.Max(r => r.Depth).Should().Be(3);
    }

    [Fact]
    public void PrivateAddresses_MaskedEverywhere_NeverInWarnings()
    {
        var d = SyntheticLocationDataset.Build();
        foreach (var home in d.PrivateResidences)
        {
            home.Address!.Display().Should().BeNull();
            home.Address.Display(releasePrivate: true)
                .Should().Contain("Synthetic Street");
            home.DisplayCoordinates().Lat.Should().BeNull();
            d.Db.Open(home.Guid)!.Place.Address!.Street.Should().BeNull();
            d.Db.Open(home.Guid, releasePrivate: true)!.Place.Address!.Street
                .Should().Contain("Synthetic Street");
            // Address never mixes into the jurisdiction chain.
            d.Db.FormatFull(home.Guid).Should().NotContain("Synthetic Street");
        }
        var livingUses = d.Uses.Where(u => u.Address is { IsPrivate: true }).ToList();
        livingUses.Should().HaveCount(30);
        livingUses.SelectMany(u => PlacePropagation.Investigate(
                d.Db, u, d.Db.ByGuid(u.PlaceGuid!.Value)!))
            .Should().OnlyContain(w => !w.Message.Contains("Synthetic Street"));
    }

    [Fact]
    public void DedupeCandidates_FindPlantedDuplicates()
    {
        var d = SyntheticLocationDataset.Build();
        var candidates = PlaceBulk.DedupeCandidates(d.Db, minScore: 90, limit: 1000);
        candidates.Should().NotBeEmpty();
        foreach (var (original, duplicate) in d.DuplicatePairs)
            candidates.Should().Contain(c =>
                (c.A.Guid == original.Guid && c.B.Guid == duplicate.Guid)
                || (c.A.Guid == duplicate.Guid && c.B.Guid == original.Guid),
                $"duplicate pair for {original.Name} should be a candidate");
        // Same name+county+state+kind scores 95; shared-id pairs are
        // already seen via the name group, so reason stays "same name".
        candidates.Count(c => c.Score >= 95).Should().BeGreaterThanOrEqualTo(12);
    }

    [Fact]
    public void PropagationPreview_ExactVsNearVariants_AtScale()
    {
        var d = SyntheticLocationDataset.Build();
        // Planted scenario subset: source + 49 exact + 12 near variants.
        var subset = d.Uses.Where(u => u.Role == "birth").Take(62).ToList();
        var preview = PlacePropagation.Preview(
            d.Db, subset, subset[0].Id, d.PropagationSourceCity);
        preview.Items.Should().HaveCount(62);
        preview.ExactCount.Should().Be(49);
        preview.VariantCount.Should().Be(12);
        preview.Items.Count(i => i.Match == PropagationMatch.SamePlaceGuid)
            .Should().Be(24);
        preview.Items.Count(i => i.Match == PropagationMatch.SameTypedString)
            .Should().Be(15);
        preview.Items.Count(i => i.Match == PropagationMatch.SameResolution)
            .Should().Be(10);
        preview.Items.Where(i => i.Match == PropagationMatch.NearVariant)
            .Should().OnlyContain(i => !i.DefaultSelected);
        preview.Items.Where(i => i.Match != PropagationMatch.NearVariant)
            .Should().OnlyContain(i => i.DefaultSelected);

        // Whole 900-use set: preview still separates exact from variant.
        var whole = PlacePropagation.Preview(
            d.Db, d.Uses, subset[0].Id, d.PropagationSourceCity);
        whole.ExactCount.Should().BeGreaterThanOrEqualTo(49);
        whole.VariantCount.Should().BeGreaterThanOrEqualTo(12);
    }

    [Fact]
    public void PropagationApply_AllExactOnly_VariantsHeld_WordingKept()
    {
        var d = SyntheticLocationDataset.Build();
        var subset = d.Uses.Where(u => u.Role == "birth").Take(62).ToList();
        var preview = PlacePropagation.Preview(
            d.Db, subset, subset[0].Id, d.PropagationSourceCity);
        var report = PlacePropagation.Apply(
            d.Db, subset, preview, PropagationSelection.All);
        report.UpdatedUseIds.Should().HaveCount(50); // source + 49 exact
        report.HeldUseIds.Should().HaveCount(12);
        report.UpdatedUses.Where(u => report.UpdatedUseIds.Contains(u.Id))
            .Should().OnlyContain(u => u.PlaceGuid == d.PropagationSourceCity.Guid);
        // Original typed wording is never rewritten by propagation.
        report.UpdatedUses.Select(u => u.TypedPlace)
            .Should().Equal(subset.Select(u => u.TypedPlace));
    }

    [Fact]
    public void Geocode_OfflineRows_PreviewApplyApprovedOnly()
    {
        var d = SyntheticLocationDataset.Build();
        var provider = new RowProvider(d.GeocodeRows);
        var preview = Geocoding.Preview(d.Db, provider);
        preview.Candidates.Should().HaveCount(15); // the coordinate-less cities
        preview.Candidates.Select(c => c.PlaceGuid)
            .Should().BeEquivalentTo(d.NoCoordinateCities.Select(c => c.Guid));
        preview.Overwrites.Should().Be(0);

        var approved = preview.Candidates.Take(5)
            .Select(c => c.PlaceGuid).ToHashSet();
        var report = Geocoding.Apply(d.Db, preview, approved,
            assertedBy: "synthetic test");
        report.Applied.Should().Be(5);
        report.HeldUnapproved.Should().Be(10);
        foreach (var guid in approved)
        {
            var place = d.Db.ByGuid(guid)!;
            place.Latitude.Should().NotBeNull();
            place.Coordinates.Should().ContainSingle()
                .Which.Provider.Should().Be("synthetic offline rows");
        }
        d.NoCoordinateCities.Count(c => d.Db.ByGuid(c.Guid)!.Latitude is null)
            .Should().Be(10);
    }

    [Fact]
    public void Geocode_OverwriteHeldWithoutSeparateApproval()
    {
        var d = SyntheticLocationDataset.Build();
        var provider = new RowProvider(d.GeocodeRows);
        var preview = Geocoding.Preview(d.Db, provider, includeExisting: true);
        var overwrite = preview.Candidates.First(c => c.WouldOverwrite);
        var before = d.Db.ByGuid(overwrite.PlaceGuid)!.Latitude;
        var report = Geocoding.Apply(d.Db, preview,
            new HashSet<Guid> { overwrite.PlaceGuid });
        report.Applied.Should().Be(0);
        report.HeldOverwrite.Should().Be(1);
        d.Db.ByGuid(overwrite.PlaceGuid)!.Latitude.Should().Be(before);
    }
}
