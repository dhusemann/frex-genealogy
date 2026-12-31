// Reference-base importers: user-supplied files only, no scraping,
// no unofficial APIs. GeoNames TSV download, GNIS pipe-delimited
// download, and a crossref CSV for Getty TGN / FamilySearch /
// Wikidata ids the user obtained through those services' own
// interfaces. Import is preview-counted and never touches local.
namespace Genealogy.Graph.Places;

public static class PlaceImporters
{
    /// <summary>
    /// GeoNames country TSV (download.geonames.org): geonameid, name,
    /// asciiname, alternatenames, latitude, longitude, feature class,
    /// feature code, country code, cc2, admin1, admin2, ...
    /// Admin codes are kept as jurisdiction text; resolve to names
    /// with the admin1/admin2 code files when supplied separately.
    /// </summary>
    public static IReadOnlyList<Place> ParseGeoNames(TextReader reader,
        IReadOnlyDictionary<string, string>? admin1Names = null,
        IReadOnlyDictionary<string, string>? admin2Names = null)
    {
        var places = new List<Place>();
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (line.Length == 0) continue;
            var f = line.Split('\t');
            if (f.Length < 15 || !long.TryParse(f[0], out _)) continue; // header/junk
            var kind = f[6] switch
            {
                "P" => PlaceKind.City,
                "A" when f[7].StartsWith("ADM2") => PlaceKind.County,
                "A" when f[7].StartsWith("ADM1") => PlaceKind.State,
                "A" when f[7].StartsWith("PCL") => PlaceKind.Country,
                "S" when f[7] == "CMTY" => PlaceKind.Cemetery,
                "S" when f[7] is "CH" or "MSQE" or "TMPL" => PlaceKind.Church,
                "S" when f[7] is "FRM" or "FRMS" => PlaceKind.Farm,
                "S" when f[7] == "SCH" => PlaceKind.School,
                "S" when f[7] == "HSP" => PlaceKind.Hospital,
                _ => PlaceKind.Other,
            };
            var alternates = f[3].Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(a => new PlaceName(a.Trim(), Source: "GeoNames alternate"))
                .Where(a => !a.Name.Equals(f[1], StringComparison.OrdinalIgnoreCase))
                .ToList();
            string? state = admin1Names is not null && admin1Names.TryGetValue($"{f[8]}.{f[10]}", out var s1) ? s1
                : f[10].Length > 0 ? f[10] : null;
            string? county = admin2Names is not null && admin2Names.TryGetValue($"{f[8]}.{f[10]}.{f[11]}", out var s2) ? s2
                : f[11].Length > 0 ? f[11] : null;
            places.Add(new Place(Guid.Empty, f[1], kind, PlaceLayer.Reference,
                ParseDouble(f[4]), ParseDouble(f[5]), alternates,
                [new JurisdictionPeriod(county, state, CountryName(f[8]), Source: "GeoNames")],
                [new ExternalPlaceRef(ExternalPlaceSystem.GeoNames, f[0])],
                "GeoNames (CC BY 4.0)"));
        }
        return places;
    }

    /// <summary>GeoNames admin1CodesASCII / admin2Codes file: code, name, ascii, geonameid.</summary>
    public static Dictionary<string, string> ParseGeoNamesAdminCodes(TextReader reader)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            var f = line.Split('\t');
            if (f.Length >= 2) map[f[0]] = f[1];
        }
        return map;
    }

    /// <summary>
    /// GNIS domestic names pipe-delimited download: FEATURE_ID|
    /// FEATURE_NAME|FEATURE_CLASS|STATE_ALPHA|STATE_NUMERIC|
    /// COUNTY_NAME|COUNTY_NUMERIC|...|PRIM_LAT_DEC|PRIM_LONG_DEC|...
    /// Header row required; columns found by name.
    /// </summary>
    public static IReadOnlyList<Place> ParseGnis(TextReader reader)
    {
        var header = reader.ReadLine()?.Split('|')
            .Select(h => h.Trim().ToUpperInvariant()).ToList() ?? [];
        int Col(string name) => header.IndexOf(name);
        int id = Col("FEATURE_ID"), name = Col("FEATURE_NAME"), cls = Col("FEATURE_CLASS"),
            state = Col("STATE_ALPHA"), county = Col("COUNTY_NAME"),
            lat = Col("PRIM_LAT_DEC"), lon = Col("PRIM_LONG_DEC");
        if (id < 0 || name < 0) throw new FormatException("GNIS file missing FEATURE_ID/FEATURE_NAME header.");
        var places = new List<Place>();
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (line.Length == 0) continue;
            var f = line.Split('|');
            string Get(int i) => i >= 0 && i < f.Length ? f[i].Trim() : "";
            if (Get(name).Length == 0) continue;
            var kind = Get(cls) switch
            {
                "Populated Place" => PlaceKind.City,
                "Civil" => PlaceKind.Township,
                "Cemetery" => PlaceKind.Cemetery,
                "Church" => PlaceKind.Church,
                "School" => PlaceKind.School,
                "Hospital" => PlaceKind.Hospital,
                _ => PlaceKind.Other,
            };
            places.Add(new Place(Guid.Empty, Get(name), kind, PlaceLayer.Reference,
                ParseDouble(Get(lat)), ParseDouble(Get(lon)), [],
                [new JurisdictionPeriod(
                    Get(county).Length > 0 ? Get(county) : null,
                    Get(state).Length > 0 ? Get(state) : null,
                    "USA", Source: "GNIS")],
                [new ExternalPlaceRef(ExternalPlaceSystem.Gnis, Get(id))],
                "GNIS (USGS)"));
        }
        return places;
    }

    /// <summary>
    /// Crossref CSV: place_guid_or_name,system,external_id[,source]
    /// system = GettyTgn | FamilySearch | Wikidata | GeoNames | Gnis.
    /// Ids the user obtained via those services; nothing is fetched.
    /// Returns applied count + unresolved rows (never guessed).
    /// </summary>
    public static (int Applied, IReadOnlyList<string> Unresolved) ApplyCrossRefs(
        PlaceDatabase db, TextReader reader)
    {
        int applied = 0;
        var unresolved = new List<string>();
        string? line; bool first = true;
        while ((line = reader.ReadLine()) is not null)
        {
            if (line.Length == 0) continue;
            var f = line.Split(',', StringSplitOptions.TrimEntries);
            if (first && f[0].Contains("place", StringComparison.OrdinalIgnoreCase)) { first = false; continue; }
            first = false;
            if (f.Length < 3 || !Enum.TryParse<ExternalPlaceSystem>(f[1], true, out var system))
            { unresolved.Add(line); continue; }
            Place? place = Guid.TryParse(f[0], out var g) ? db.ByGuid(g)
                : db.Search(f[0]).FirstOrDefault(p =>
                    p.Name.Equals(f[0], StringComparison.OrdinalIgnoreCase));
            if (place is null) { unresolved.Add(line); continue; }
            db.AddCrossRef(place.Guid, new ExternalPlaceRef(system, f[2]));
            applied++;
        }
        return (applied, unresolved);
    }

    private static double? ParseDouble(string s)
        => double.TryParse(s, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : null;

    private static string CountryName(string code) => code.ToUpperInvariant() switch
    {
        "US" => "USA", "DE" => "Germany", "GB" => "United Kingdom",
        "CA" => "Canada", "MX" => "Mexico", "FR" => "France",
        "PL" => "Poland", "UA" => "Ukraine", "RU" => "Russia",
        _ => code,
    };
}
