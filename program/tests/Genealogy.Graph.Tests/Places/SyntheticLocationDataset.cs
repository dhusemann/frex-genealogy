// Deterministic SYNTHETIC location dataset (2026-12-31): 300 labelled
// synthetic persons, no real names, built to exercise place search /
// standardize / investigate / propagation / dedupe / containers /
// geocoding at scale. Same GUIDs, names and counts on every build:
// no Random, no clock. Traps planted on purpose: same-name cities in
// six states, a city filed under a far-away county in each state,
// historical names + jurisdiction periods, duplicate place records,
// cemetery section/lot/plot containers, living-private addresses,
// coordinate-less cities with offline geocode rows, and propagation
// exact matches vs near variants.
using Genealogy.Graph.Places;

namespace Genealogy.Graph.Tests.Places;

public sealed record SyntheticPerson(
    string Id, string Name, int BirthYear, int? DeathYear, bool Living);

public sealed record SyntheticLocationData(
    PlaceDatabase Db,
    IReadOnlyList<SyntheticPerson> Persons,
    IReadOnlyList<EventPlaceUse> Uses,
    IReadOnlyList<PersonPlaceLink> Links,
    IReadOnlyList<Place> Cities,
    IReadOnlyList<Place> Counties,
    IReadOnlyList<Place> Cemeteries,
    IReadOnlyList<Place> Plots,
    IReadOnlyList<Place> HistoricalCities,
    IReadOnlyList<Place> FarCountyCities,
    IReadOnlyList<Place> NoCoordinateCities,
    IReadOnlyList<Place> PrivateResidences,
    IReadOnlyList<(Place Original, Place Duplicate)> DuplicatePairs,
    IReadOnlyList<Place> GeocodeRows,
    Place PropagationSourceCity,
    Place FirstCemetery,
    Place FirstPlot);

public static class SyntheticLocationDataset
{
    public const int PersonCount = 300;
    public const int PlaceCount = 376; // 30 counties + 60 cities + 12 duplicates
                                       // + 220 cemetery tree + 24 church tree
                                       // + 30 private residences
    public const int UseCount = 900;   // birth + death/residence + burial/residence
    public const int LinkCount = 900;

    private static readonly (string State, double Lat, double Lon)[] States =
    [
        ("Illinois", 40.0, -89.0), ("Missouri", 38.5, -92.5),
        ("Iowa", 42.0, -93.5), ("Texas", 31.0, -99.0),
        ("Nebraska", 41.5, -99.5), ("Kansas", 38.5, -98.0),
    ];

    private static readonly string[] CountyNames =
        ["Ashford", "Birchwood", "Cedarfield", "Dunmore", "Elmsworth"];

    // Same ten city names in every state: the same-name trap at scale.
    private static readonly string[] CityNames =
    [
        "Springfield", "Greenville", "Salem", "Madison", "Clinton",
        "Franklin", "Marion", "Georgetown", "Riverside", "Oakdale",
    ];

    private static readonly string[] GivenNames =
    [
        "Ada", "Bram", "Cleo", "Dario", "Elin", "Fenn", "Gaia", "Hollis",
        "Iona", "Jasper", "Kira", "Lorn", "Mira", "Nils", "Opal", "Perrin",
        "Quilla", "Rune", "Sable", "Tobin",
    ];

    private static readonly string[] Surnames =
    [
        "Ashworth", "Bellmere", "Copperfield", "Dunhill", "Emberly",
        "Fairmont", "Goldleaf", "Holloway", "Ironwood", "Juniper",
        "Kestrel", "Larkspur", "Millbrook", "Northgate", "Oakenfold",
        "Pemberton", "Quillan", "Ravenwood", "Stonebridge", "Thistledown",
    ];

    public static SyntheticLocationData Build()
    {
        var db = new PlaceDatabase();
        var guidCounter = 0;
        Guid NextGuid() => Guid.Parse(
            $"00000000-0000-4000-8000-{++guidCounter:D12}");
        const string src = "synthetic location dataset";

        // Counties: five per state, spread far apart so a city filed
        // under the wrong one is hundreds of km from its county record.
        var counties = new List<Place>();
        var countyByState = new List<Place[]>();
        foreach (var (state, baseLat, baseLon) in States)
        {
            var row = new Place[CountyNames.Length];
            for (var i = 0; i < CountyNames.Length; i++)
                row[i] = db.AddLocal(CountyNames[i], PlaceKind.County,
                    state: state, country: "USA",
                    lat: baseLat + (i - 2) * 1.5, lon: baseLon + (i - 2) * 1.8,
                    source: src, guid: NextGuid());
            countyByState.Add(row);
            counties.AddRange(row);
        }

        // Cities: ten same names per state. Greenville in each state is
        // filed under Elmsworth (far county) while sitting near
        // Birchwood: the opposite-side-of-the-state trap. First twenty
        // cities carry a historical name and jurisdiction periods.
        // Every fourth city has no coordinates (geocode fodder).
        var cities = new List<Place>();
        var historical = new List<Place>();
        var farCounty = new List<Place>();
        var noCoords = new List<Place>();
        var geocodeRows = new List<Place>();
        for (var s = 0; s < States.Length; s++)
        for (var j = 0; j < CityNames.Length; j++)
        {
            var idx = s * CityNames.Length + j;
            var (state, _, _) = States[s];
            var homeCounty = countyByState[s][j % CountyNames.Length];
            var filedCounty = j == 1 ? countyByState[s][4] : homeCounty;
            var hasCoords = idx % 4 != 2; // far-county Greenvilles keep coords
            var lat = homeCounty.Latitude!.Value + 0.04;
            var lon = homeCounty.Longitude!.Value + 0.04;
            var refs = new List<ExternalPlaceRef>();
            if (!hasCoords) refs.Add(new(ExternalPlaceSystem.GeoNames, $"SYN-GEO-{idx:D3}"));
            if (idx < 12) refs.Add(new(ExternalPlaceSystem.Gnis, $"SYN-DUP-{idx:D3}"));

            Place city;
            if (idx < 20)
            {
                var oldCounty = CountyNames[(j + 1) % CountyNames.Length];
                city = db.AddLocal(CityNames[j], PlaceKind.City,
                    lat: hasCoords ? lat : null, lon: hasCoords ? lon : null,
                    source: src, guid: NextGuid(),
                    names: [new PlaceName($"Old {CityNames[j]}", 1800, 1880, Source: src)],
                    jurisdictions:
                    [
                        new JurisdictionPeriod(oldCounty, state, "USA", 1800, 1850, src),
                        new JurisdictionPeriod(filedCounty.Name, state, "USA", 1851, null, src),
                        new JurisdictionPeriod(filedCounty.Name, state, "USA", Source: src),
                    ],
                    refs: refs);
                historical.Add(city);
            }
            else
            {
                city = db.AddLocal(CityNames[j], PlaceKind.City,
                    county: filedCounty.Name, state: state, country: "USA",
                    lat: hasCoords ? lat : null, lon: hasCoords ? lon : null,
                    source: src, guid: NextGuid(), refs: refs);
            }
            cities.Add(city);
            if (j == 1) farCounty.Add(city);
            if (!hasCoords)
            {
                noCoords.Add(city);
                geocodeRows.Add(new Place(NextGuid(), city.Name, PlaceKind.City,
                    PlaceLayer.Reference, lat, lon,
                    Jurisdictions: [new JurisdictionPeriod(
                        filedCounty.Name, state, "USA", Source: src)],
                    ExternalRefs: refs, Source: src));
            }
        }
        // Five geocode rows for cities that already have coordinates,
        // offset enough to count as overwrites.
        for (var i = 0; i < 5; i++)
        {
            var c = cities[new[] { 0, 1, 3, 4, 5 }[i]]; // all have coords
            var j = c.JurisdictionAsOf(null)!;
            geocodeRows.Add(new Place(NextGuid(), c.Name, PlaceKind.City,
                PlaceLayer.Reference, c.Latitude!.Value + 0.5, c.Longitude!.Value,
                Jurisdictions: [new JurisdictionPeriod(j.County, j.State, "USA", Source: src)],
                Source: src));
        }

        // Duplicate records of the first twelve cities: same name,
        // county, state and shared upstream id. Dedupe fodder; the
        // originals were inserted first so standardize ties keep them.
        var duplicatePairs = new List<(Place, Place)>();
        for (var i = 0; i < 12; i++)
        {
            var orig = cities[i];
            var j = orig.JurisdictionAsOf(null)!;
            var dup = db.AddLocal(orig.Name, PlaceKind.City,
                county: j.County, state: j.State, country: "USA",
                lat: (orig.Latitude ?? 40.0) + 0.01,
                lon: (orig.Longitude ?? -89.0) + 0.01,
                source: src, guid: NextGuid(),
                refs: orig.Refs.Where(r => r.System == ExternalPlaceSystem.Gnis));
            duplicatePairs.Add((orig, dup));
        }

        // Cemetery containers: 10 cemeteries x 3 sections x 2 lots x
        // 2 plots = 220 places, survey media on each cemetery.
        var cemeteries = new List<Place>();
        var plots = new List<Place>();
        for (var c = 0; c < 10; c++)
        {
            var host = cities[c * 6];
            var hj = host.JurisdictionAsOf(null)!;
            var cemetery = db.AddLocal($"Synthetic Cemetery {c + 1:D2}",
                PlaceKind.Cemetery, county: hj.County, state: hj.State,
                country: "USA", lat: (host.Latitude ?? 40.0) + 0.02,
                lon: (host.Longitude ?? -89.0) + 0.02, source: src,
                guid: NextGuid(),
                media:
                [
                    new PlaceMediaRef(PlaceMediaKind.Survey,
                        $"synthetic://cemetery-{c + 1:D2}/survey",
                        $"Synthetic Cemetery {c + 1:D2} survey", src),
                    new PlaceMediaRef(PlaceMediaKind.Photo,
                        $"synthetic://cemetery-{c + 1:D2}/private-photo",
                        "Private photo", src, PlacePrivacy.LivingPrivate),
                ]);
            cemeteries.Add(cemetery);
            for (var section = 0; section < 3; section++)
            {
                var sec = db.AddLocal($"Section {(char)('A' + section)}",
                    PlaceKind.Section, county: hj.County, state: hj.State,
                    country: "USA", lat: cemetery.Latitude, lon: cemetery.Longitude,
                    source: src, guid: NextGuid(), parentPlaceGuid: cemetery.Guid);
                for (var lot = 1; lot <= 2; lot++)
                {
                    var lotPlace = db.AddLocal($"Lot {lot}", PlaceKind.Lot,
                        county: hj.County, state: hj.State, country: "USA",
                        lat: cemetery.Latitude, lon: cemetery.Longitude,
                        source: src, guid: NextGuid(), parentPlaceGuid: sec.Guid);
                    for (var plot = 1; plot <= 2; plot++)
                        plots.Add(db.AddLocal($"Plot {plot}", PlaceKind.Plot,
                            county: hj.County, state: hj.State, country: "USA",
                            lat: cemetery.Latitude, lon: cemetery.Longitude,
                            source: src, guid: NextGuid(),
                            parentPlaceGuid: lotPlace.Guid));
                }
            }
        }

        // Church containers: 6 churches x (1 building + 2 rooms) = 24.
        for (var c = 0; c < 6; c++)
        {
            var host = cities[c * 10 + 2];
            var hj = host.JurisdictionAsOf(null)!;
            var church = db.AddLocal($"Synthetic Church {c + 1:D2}",
                PlaceKind.Church, county: hj.County, state: hj.State,
                country: "USA", lat: (host.Latitude ?? 40.0) + 0.03,
                lon: (host.Longitude ?? -89.0) + 0.03, source: src,
                guid: NextGuid());
            var building = db.AddLocal("Main Building", PlaceKind.Building,
                county: hj.County, state: hj.State, country: "USA",
                lat: church.Latitude, lon: church.Longitude, source: src,
                guid: NextGuid(), parentPlaceGuid: church.Guid);
            for (var room = 1; room <= 2; room++)
                db.AddLocal($"Room {room}", PlaceKind.Room,
                    county: hj.County, state: hj.State, country: "USA",
                    lat: church.Latitude, lon: church.Longitude, source: src,
                    guid: NextGuid(), parentPlaceGuid: building.Guid);
        }

        // Living-private residences with private street addresses.
        var residences = new List<Place>();
        for (var i = 0; i < 30; i++)
        {
            var host = cities[i * 2];
            var hj = host.JurisdictionAsOf(null)!;
            residences.Add(db.AddLocal($"Synthetic Residence {i + 1:D3}",
                PlaceKind.Building, county: hj.County, state: hj.State,
                country: "USA", lat: (host.Latitude ?? 40.0) + 0.01,
                lon: (host.Longitude ?? -89.0) + 0.01, source: src,
                guid: NextGuid(),
                address: new PlaceAddress(
                    Street: $"{100 + i} Synthetic Street",
                    PostalCode: $"900{i:D2}",
                    Original: $"{100 + i} Synthetic Street, {host.Name}, {hj.State}, USA",
                    Privacy: PlacePrivacy.LivingPrivate,
                    FromYear: 2015, Source: src),
                privacy: PlacePrivacy.LivingPrivate));
        }

        // 300 synthetic persons: 270 deceased, 30 living.
        var persons = new List<SyntheticPerson>();
        for (var i = 0; i < PersonCount; i++)
        {
            var living = i >= 270;
            var birth = living ? 1980 + i % 40 : 1800 + i * 37 % 170;
            persons.Add(new SyntheticPerson(
                $"syn-person-{i + 1:D3}",
                $"Synthetic {GivenNames[i % GivenNames.Length]} " +
                $"{Surnames[i * 7 % Surnames.Length]} {i + 1:D3}",
                birth,
                living ? null : Math.Min(birth + 40 + i % 50, 2024),
                living));
        }

        // Three event place uses + links per person.
        var uses = new List<EventPlaceUse>();
        var links = new List<PersonPlaceLink>();
        for (var i = 0; i < PersonCount; i++)
        {
            var person = persons[i];
            var birthCity = cities[i % cities.Count];
            var deathCity = cities[(i * 7 + 3) % cities.Count];
            var endYear = person.DeathYear ?? 2024;
            uses.Add(new EventPlaceUse(
                $"use-{i:D3}-birth", person.Id, "birth", person.Name,
                person.BirthYear, birthCity.Guid, birthCity.Format(person.BirthYear)));
            links.Add(new PersonPlaceLink(person.Id, birthCity.Guid, "birth"));

            if (person.Living)
            {
                var home = residences[i - 270];
                uses.Add(new EventPlaceUse(
                    $"use-{i:D3}-residence", person.Id, "residence", person.Name,
                    2024, home.Guid, home.Format(2024),
                    Address: home.Address,
                    Latitude: home.Latitude, Longitude: home.Longitude));
                links.Add(new PersonPlaceLink(person.Id, home.Guid, "residence"));
                uses.Add(new EventPlaceUse(
                    $"use-{i:D3}-residence-city", person.Id, "residence",
                    person.Name, 2024, deathCity.Guid, deathCity.Format(2024)));
                links.Add(new PersonPlaceLink(person.Id, deathCity.Guid, "residence"));
            }
            else
            {
                uses.Add(new EventPlaceUse(
                    $"use-{i:D3}-death", person.Id, "death", person.Name,
                    endYear, deathCity.Guid, deathCity.Format(endYear)));
                links.Add(new PersonPlaceLink(person.Id, deathCity.Guid, "death"));
                var plot = plots[i % plots.Count];
                uses.Add(new EventPlaceUse(
                    $"use-{i:D3}-burial", person.Id, "burial", person.Name,
                    endYear, plot.Guid, db.FormatFull(plot.Guid, endYear)));
                links.Add(new PersonPlaceLink(person.Id, plot.Guid, "burial"));
            }
        }

        // Propagation scenario on Springfield, Ashford, Illinois:
        // first 62 birth uses become source + exact matches (same GUID,
        // same typed string, typed variant standardising to the same
        // record) + near variants (Springfield in other states).
        var sourceCity = cities[0];
        var springfields = cities.Where(c => c.Name == "Springfield").ToList();
        EventPlaceUse Birth(int i) => uses[i * 3];
        void SetBirth(int i, EventPlaceUse use) => uses[i * 3] = use;
        for (var i = 0; i < 25; i++)
            SetBirth(i, Birth(i) with
            {
                Year = 1900,
                PlaceGuid = sourceCity.Guid,
                TypedPlace = "Springfield, Ashford, Illinois, USA",
            });
        for (var i = 25; i < 40; i++)
            SetBirth(i, Birth(i) with
            {
                Year = 1900,
                PlaceGuid = null,
                TypedPlace = "Springfield, Ashford, Illinois, USA",
            });
        for (var i = 40; i < 50; i++)
            SetBirth(i, Birth(i) with
            {
                Year = 1900,
                PlaceGuid = null,
                TypedPlace = "Springfield, Ashford County, IL",
            });
        for (var i = 50; i < 62; i++)
        {
            var other = springfields[1 + i % (springfields.Count - 1)];
            SetBirth(i, Birth(i) with
            {
                PlaceGuid = other.Guid,
                TypedPlace = other.Format(Birth(i).Year),
            });
        }

        return new SyntheticLocationData(
            db, persons, uses, links, cities, counties, cemeteries, plots,
            historical, farCounty, noCoords, residences, duplicatePairs,
            geocodeRows, sourceCity, cemeteries[0], plots[0]);
    }
}
