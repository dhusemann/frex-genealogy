// Location database layer (project author, 2026-12-31): a standard
// reference base (GeoNames / GNIS / Getty TGN / FamilySearch ids,
// user-supplied files only — no scraping) with a LOCAL additions
// overlay on top. Upstream re-imports replace reference rows only;
// local places, historical names and jurisdiction periods are never
// overwritten. Every place carries a permanent GUID; workbench,
// FAN and cemetery reference the GUID, not a typed string.
namespace Genealogy.Graph.Places;

public enum PlaceKind { City, Town, Village, County, State, Country, Township, Cemetery, Church, Farm, School, Hospital, Other }
public enum PlaceLayer { Reference, Local }
public enum ExternalPlaceSystem { GeoNames, Gnis, GettyTgn, FamilySearch, Wikidata, OpenStreetMap }

public sealed record PlaceName(string Name, int? FromYear = null, int? ToYear = null,
    string? Language = null, string? Source = null)
{
    public bool ValidIn(int year) => (FromYear is null || FromYear <= year) && (ToYear is null || ToYear >= year);
}

/// <summary>Jurisdiction chain valid for a period: county/state/country as of a year.</summary>
public sealed record JurisdictionPeriod(
    string? County, string? State, string? Country,
    int? FromYear = null, int? ToYear = null, string? Source = null,
    Guid? CountyPlaceGuid = null)
{
    public bool ValidIn(int year) => (FromYear is null || FromYear <= year) && (ToYear is null || ToYear >= year);
}

public sealed record ExternalPlaceRef(ExternalPlaceSystem System, string Id);

public sealed record Place(
    Guid Guid, string Name, PlaceKind Kind, PlaceLayer Layer,
    double? Latitude = null, double? Longitude = null,
    IReadOnlyList<PlaceName>? AlternateNames = null,
    IReadOnlyList<JurisdictionPeriod>? Jurisdictions = null,
    IReadOnlyList<ExternalPlaceRef>? ExternalRefs = null,
    string? Source = null, string? Note = null)
{
    public IReadOnlyList<PlaceName> Names => AlternateNames ?? [];
    public IReadOnlyList<JurisdictionPeriod> JurisdictionList => Jurisdictions ?? [];
    public IReadOnlyList<ExternalPlaceRef> Refs => ExternalRefs ?? [];

    /// <summary>Name as of a year (historical name wins inside its period).</summary>
    public string NameAsOf(int? year)
    {
        if (year is { } y)
        {
            var hist = Names.FirstOrDefault(n => n.ValidIn(y)
                && (n.FromYear is not null || n.ToYear is not null));
            if (hist is not null) return hist.Name;
        }
        return Name;
    }

    public JurisdictionPeriod? JurisdictionAsOf(int? year)
    {
        if (year is { } y)
        {
            var p = JurisdictionList.FirstOrDefault(j => j.ValidIn(y)
                && (j.FromYear is not null || j.ToYear is not null));
            if (p is not null) return p;
        }
        return JurisdictionList.FirstOrDefault(j => j.FromYear is null && j.ToYear is null)
               ?? JurisdictionList.FirstOrDefault();
    }

    /// <summary>project author format: city, county (no "County"), state, country.</summary>
    public string Format(int? year = null)
    {
        var j = JurisdictionAsOf(year);
        var parts = new List<string> { NameAsOf(year) };
        if (Kind is not (PlaceKind.County or PlaceKind.State or PlaceKind.Country)
            && !string.IsNullOrWhiteSpace(j?.County))
            parts.Add(StripCounty(j!.County!));
        if (Kind is not (PlaceKind.State or PlaceKind.Country)
            && !string.IsNullOrWhiteSpace(j?.State))
            parts.Add(j!.State!);
        if (Kind is not PlaceKind.Country && !string.IsNullOrWhiteSpace(j?.Country))
            parts.Add(j!.Country!);
        return string.Join(", ", parts);
    }

    public static string StripCounty(string county)
    {
        var c = county.Trim();
        foreach (var suffix in new[] { " County", " Co.", " Co", " Parish" })
            if (c.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                return c[..^suffix.Length].Trim();
        return c;
    }
}

/// <summary>Deleted place: GUID stays reserved, erasure propagates (FREX).</summary>
public sealed record PlaceTombstone(Guid Guid, string Reason, DateTimeOffset DeletedAt, string? DeletedBy = null);

public sealed record PlaceImportReport(
    string Source, int Added, int Updated, int Skipped,
    int LocalPreserved, IReadOnlyList<string> Warnings);

/// <summary>
/// Reference base + local overlay. Reference re-import updates only
/// reference rows (matched by external ref); local rows and local
/// annotations on reference places survive every upstream update.
/// </summary>
public sealed class PlaceDatabase
{
    private readonly Dictionary<Guid, Place> _places = [];
    // Local annotations pinned to a reference GUID: extra names,
    // jurisdiction periods, crossrefs — merged at read time.
    private readonly Dictionary<Guid, List<PlaceName>> _localNames = [];
    private readonly Dictionary<Guid, List<JurisdictionPeriod>> _localJurisdictions = [];
    private readonly Dictionary<Guid, List<ExternalPlaceRef>> _localRefs = [];

    private readonly List<PlaceTombstone> _tombstones = [];
    public IReadOnlyList<PlaceTombstone> Tombstones => _tombstones;
    public bool IsTombstoned(Guid guid) => _tombstones.Any(t => t.Guid == guid);

    /// <summary>Delete a place, leaving a tombstone GUID. Local delete
    /// is a human decision; imports never call this unapproved.</summary>
    public bool Delete(Guid guid, string reason, string? deletedBy = null)
    {
        if (!_places.Remove(guid)) return false;
        _localNames.Remove(guid); _localJurisdictions.Remove(guid); _localRefs.Remove(guid);
        _tombstones.Add(new PlaceTombstone(guid, reason, DateTimeOffset.UtcNow, deletedBy));
        return true;
    }

    internal void AddTombstone(PlaceTombstone t)
    {
        _places.Remove(t.Guid);
        if (!IsTombstoned(t.Guid)) _tombstones.Add(t);
    }

    internal void PutImported(Place place) => _places[place.Guid] = place;

    public int Count => _places.Count;
    public int LocalCount => _places.Values.Count(p => p.Layer == PlaceLayer.Local);
    public IReadOnlyCollection<Place> All => _places.Values.Select(Merge).ToList();

    public Place? ByGuid(Guid guid) => _places.TryGetValue(guid, out var p) ? Merge(p) : null;

    public Place? ByExternalRef(ExternalPlaceSystem system, string id)
        => All.FirstOrDefault(p => p.Refs.Any(r => r.System == system
            && r.Id.Equals(id, StringComparison.OrdinalIgnoreCase)));

    private Place Merge(Place p)
    {
        var names = p.Names.ToList();
        if (_localNames.TryGetValue(p.Guid, out var ln)) names.AddRange(ln);
        var juris = p.JurisdictionList.ToList();
        if (_localJurisdictions.TryGetValue(p.Guid, out var lj)) juris.InsertRange(0, lj);
        var refs = p.Refs.ToList();
        if (_localRefs.TryGetValue(p.Guid, out var lr))
            foreach (var r in lr) if (!refs.Contains(r)) refs.Add(r);
        return p with { AlternateNames = names, Jurisdictions = juris, ExternalRefs = refs };
    }

    /// <summary>Add a local place (cemetery/church/farm/historical...). Never overwritten upstream.</summary>
    public Place AddLocal(string name, PlaceKind kind, string? county = null,
        string? state = null, string? country = null, double? lat = null, double? lon = null,
        string? source = null, Guid? guid = null,
        IEnumerable<PlaceName>? names = null, IEnumerable<JurisdictionPeriod>? jurisdictions = null,
        IEnumerable<ExternalPlaceRef>? refs = null)
    {
        var juris = jurisdictions?.ToList() ?? [];
        if (county is not null || state is not null || country is not null)
            juris.Add(new JurisdictionPeriod(county, state, country, Source: source));
        var place = new Place(guid ?? Guid.NewGuid(), name, kind, PlaceLayer.Local,
            lat, lon, names?.ToList() ?? [], juris, refs?.ToList() ?? [], source);
        _places[place.Guid] = place;
        return place;
    }

    /// <summary>Pin a local historical name / jurisdiction / crossref onto any place.</summary>
    public void AddLocalName(Guid guid, PlaceName name)
        => (_localNames.TryGetValue(guid, out var l) ? l : _localNames[guid] = []).Add(name);
    public void AddLocalJurisdiction(Guid guid, JurisdictionPeriod period)
        => (_localJurisdictions.TryGetValue(guid, out var l) ? l : _localJurisdictions[guid] = []).Add(period);
    public void AddCrossRef(Guid guid, ExternalPlaceRef r)
        => (_localRefs.TryGetValue(guid, out var l) ? l : _localRefs[guid] = []).Add(r);

    /// <summary>
    /// Import reference rows. Existing reference row with same external
    /// ref is updated in place (same GUID, so links survive); local
    /// rows/annotations are untouched and counted as preserved.
    /// </summary>
    public PlaceImportReport ImportReference(string source, IEnumerable<Place> rows)
    {
        int added = 0, updated = 0, skipped = 0;
        var warnings = new List<string>();
        foreach (var row in rows)
        {
            if (string.IsNullOrWhiteSpace(row.Name)) { skipped++; continue; }
            var existing = row.Refs
                .Select(r => ByExternalRef(r.System, r.Id))
                .FirstOrDefault(p => p is not null);
            if (row.Guid != Guid.Empty && IsTombstoned(row.Guid))
            { skipped++; warnings.Add($"'{row.Name}' GUID is tombstoned; not resurrected."); continue; }
            if (existing is { Layer: PlaceLayer.Local })
            {
                // Upstream must never overwrite a local place.
                skipped++;
                warnings.Add($"'{row.Name}' matches local place {existing.Guid}; upstream row skipped, local preserved.");
                continue;
            }
            if (existing is not null)
            {
                _places[existing.Guid] = row with { Guid = existing.Guid, Layer = PlaceLayer.Reference };
                updated++;
            }
            else
            {
                var guid = row.Guid == Guid.Empty ? Guid.NewGuid() : row.Guid;
                _places[guid] = row with { Guid = guid, Layer = PlaceLayer.Reference };
                added++;
            }
        }
        return new PlaceImportReport(source, added, updated, skipped, LocalCount, warnings);
    }

    /// <summary>Search current + historical names; local first, then exact, then prefix.</summary>
    public IReadOnlyList<Place> Search(string query, int? year = null, int limit = 20)
    {
        var q = Normalize(query);
        if (q.Length == 0) return [];
        return All
            .Select(p => (Place: p, Score: Score(p, q, year)))
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Place.Name, StringComparer.OrdinalIgnoreCase)
            .Take(limit).Select(x => x.Place).ToList();
    }

    private static int Score(Place p, string q, int? year)
    {
        int best = 0;
        foreach (var name in new[] { p.NameAsOf(year) }.Concat(p.Names.Select(n => n.Name)))
        {
            var n = Normalize(name);
            if (n == q) best = Math.Max(best, 100);
            else if (n.StartsWith(q, StringComparison.Ordinal)) best = Math.Max(best, 70);
            else if (n.Contains(q, StringComparison.Ordinal)) best = Math.Max(best, 40);
        }
        if (best > 0 && p.Layer == PlaceLayer.Local) best += 5;
        return best;
    }

    /// <summary>
    /// Standardize a typed place string ("Quincy, Adams County, IL")
    /// to the best matching place + project author format, or null.
    /// </summary>
    public (Place Place, string Standardized)? Standardize(string typed, int? year = null)
    {
        var parts = typed.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return null;
        var candidates = Search(parts[0], year, 50);
        Place? best = null; int bestScore = -1;
        foreach (var c in candidates)
        {
            int score = Score(c, Normalize(parts[0]), year);
            var j = c.JurisdictionAsOf(year);
            foreach (var part in parts.Skip(1))
            {
                var np = Normalize(Place.StripCounty(part));
                if (j?.County is not null && Normalize(Place.StripCounty(j.County)) == np) score += 30;
                if (j?.State is not null && (Normalize(j.State) == np
                    || StateNames.TryGetValue(np, out var full) && Normalize(j.State) == Normalize(full)
                    || StateNames.Any(kv => Normalize(kv.Value) == np && Normalize(j.State) == kv.Key))) score += 30;
                if (j?.Country is not null && Normalize(j.Country) == np) score += 20;
            }
            if (score > bestScore) { bestScore = score; best = c; }
        }
        return best is null ? null : (best, best.Format(year));
    }

    internal static string Normalize(string s)
        => string.Join(' ', s.Trim().ToLowerInvariant()
            .Replace(".", "").Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private static readonly Dictionary<string, string> StateNames = new()
    {
        ["il"] = "Illinois", ["mo"] = "Missouri", ["ia"] = "Iowa", ["tx"] = "Texas",
        ["ne"] = "Nebraska", ["ks"] = "Kansas", ["oh"] = "Ohio", ["in"] = "Indiana",
        ["ky"] = "Kentucky", ["pa"] = "Pennsylvania", ["ny"] = "New York", ["ok"] = "Oklahoma",
    };
}
