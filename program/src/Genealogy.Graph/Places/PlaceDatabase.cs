// Location database layer (project author, 2026-12-31): a standard
// reference base (GeoNames / GNIS / Getty TGN / FamilySearch ids,
// user-supplied files only — no scraping) with a LOCAL additions
// overlay on top. Upstream re-imports replace reference rows only;
// local places, historical names and jurisdiction periods are never
// overwritten. Every place carries a permanent GUID; workbench,
// FAN and cemetery reference the GUID, not a typed string.
namespace Genealogy.Graph.Places;

public enum PlaceKind { City, Town, Village, County, State, Country, Township, Cemetery, Church, Farm, School, Hospital, Section, Lot, Plot, Building, Ward, Room, Field, Campus, Other }
public enum PlacePrivacy { Public, Private, LivingPrivate }
public enum PlaceMediaKind { Survey, Map, Photo, Document, Other }
public enum CoordinatePrecision { Exact, Address, Place, Locality, County, State, Country, Unknown }

/// <summary>Coordinates as an assertion: value + precision + source +
/// date asserted. Competing assertions coexist; current lat/lon is
/// the accepted conclusion, never silently overwritten.</summary>
public sealed record CoordinateAssertion(
    double Latitude, double Longitude,
    CoordinatePrecision Precision = CoordinatePrecision.Place,
    string? Source = null, DateTimeOffset? AssertedAt = null,
    string? AssertedBy = null, double Confidence = 0.8,
    string? Provider = null, string? ProviderId = null);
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

/// <summary>Street address: separate structured field, never mixed into
/// the place name or jurisdiction display chain. Private by default for
/// living people; masked in display/export unless explicitly released.</summary>
public sealed record PlaceAddress(
    string? Street = null, string? Unit = null, string? PostalCode = null,
    string? Original = null, PlacePrivacy Privacy = PlacePrivacy.LivingPrivate,
    int? FromYear = null, int? ToYear = null, string? Source = null)
{
    public bool IsPrivate => Privacy != PlacePrivacy.Public;
    public string? Display(bool releasePrivate = false)
    {
        if (IsPrivate && !releasePrivate) return null;
        var parts = new[] { Street, Unit, PostalCode }
            .Where(x => !string.IsNullOrWhiteSpace(x));
        var joined = string.Join(", ", parts);
        return joined.Length > 0 ? joined : Original;
    }
    public PlaceAddress Redacted() => this with
        { Street = null, Unit = null, PostalCode = null, Original = null };
}

/// <summary>Survey/map/photo/document attached to a (container) place.</summary>
public sealed record PlaceMediaRef(
    PlaceMediaKind Kind, string Uri, string? Title = null,
    string? Source = null, PlacePrivacy Privacy = PlacePrivacy.Public);

/// <summary>Person-card link: person -> place GUID with a role
/// (burial, residence, birth...). Opening it resolves the container.</summary>
public sealed record PersonPlaceLink(
    string PersonId, Guid PlaceGuid, string Role, string? Note = null);

/// <summary>Opened container: place, container path, direct children,
/// all descendants, media (survey/map/photos). Burials/adjacency are
/// joined by the caller on CemeteryPlaceGuid / plot GUID.</summary>
public sealed record PlaceContainerView(
    Place Place, IReadOnlyList<Place> Path, IReadOnlyList<Place> Children,
    IReadOnlyList<Place> Descendants, IReadOnlyList<PlaceMediaRef> Media);

public sealed record Place(
    Guid Guid, string Name, PlaceKind Kind, PlaceLayer Layer,
    double? Latitude = null, double? Longitude = null,
    IReadOnlyList<PlaceName>? AlternateNames = null,
    IReadOnlyList<JurisdictionPeriod>? Jurisdictions = null,
    IReadOnlyList<ExternalPlaceRef>? ExternalRefs = null,
    string? Source = null, string? Note = null)
{
    /// <summary>Container parent (cemetery>section>lot>plot etc.).
    /// Distinct from jurisdiction parent: containment is physical.</summary>
    public Guid? ParentPlaceGuid { get; init; }
    public PlaceAddress? Address { get; init; }
    /// <summary>Original wording as written in the source, verbatim.</summary>
    public string? OriginalWording { get; init; }
    public PlacePrivacy Privacy { get; init; } = PlacePrivacy.Public;
    public IReadOnlyList<PlaceMediaRef>? MediaRefs { get; init; }
    public IReadOnlyList<PlaceMediaRef> Media => MediaRefs ?? [];
    public IReadOnlyList<CoordinateAssertion>? CoordinateAssertions { get; init; }
    public IReadOnlyList<CoordinateAssertion> Coordinates => CoordinateAssertions ?? [];
    /// <summary>Coordinates masked for living-private places.</summary>
    public (double? Lat, double? Lon) DisplayCoordinates(bool releasePrivate = false)
        => !releasePrivate && Privacy == PlacePrivacy.LivingPrivate
            ? (null, null) : (Latitude, Longitude);
    public bool IsContainerKind => Kind is PlaceKind.Cemetery or PlaceKind.Section
        or PlaceKind.Lot or PlaceKind.Church or PlaceKind.Hospital
        or PlaceKind.Farm or PlaceKind.School or PlaceKind.Building
        or PlaceKind.Campus or PlaceKind.City or PlaceKind.Town;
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

/// <summary>Full persistence snapshot: raw reference/local rows plus the
/// local overlay annotations, kept distinct so upstream re-import can
/// never overwrite local work after a restart.</summary>
public sealed record PlaceDatabaseSnapshot(
    IReadOnlyList<Place> Places,
    IReadOnlyList<PlaceTombstone> Tombstones,
    IReadOnlyDictionary<Guid, List<PlaceName>> LocalNames,
    IReadOnlyDictionary<Guid, List<JurisdictionPeriod>> LocalJurisdictions,
    IReadOnlyDictionary<Guid, List<ExternalPlaceRef>> LocalRefs);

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
    /// <summary>Replace a place record (approved edits/merges/geocode).</summary>
    public void Replace(Place place) => _places[place.Guid] = place;
    public bool SetParent(Guid guid, Guid? parent)
    {
        if (!_places.TryGetValue(guid, out var p)) return false;
        _places[guid] = p with { ParentPlaceGuid = parent };
        return true;
    }

    public PlaceDatabaseSnapshot Snapshot() => new(
        _places.Values.ToList(), _tombstones.ToList(),
        _localNames.ToDictionary(kv => kv.Key, kv => kv.Value.ToList()),
        _localJurisdictions.ToDictionary(kv => kv.Key, kv => kv.Value.ToList()),
        _localRefs.ToDictionary(kv => kv.Key, kv => kv.Value.ToList()));

    public void Restore(PlaceDatabaseSnapshot snap)
    {
        _places.Clear(); _tombstones.Clear();
        _localNames.Clear(); _localJurisdictions.Clear(); _localRefs.Clear();
        foreach (var p in snap.Places) _places[p.Guid] = p;
        _tombstones.AddRange(snap.Tombstones);
        foreach (var (k, v) in snap.LocalNames) _localNames[k] = v.ToList();
        foreach (var (k, v) in snap.LocalJurisdictions) _localJurisdictions[k] = v.ToList();
        foreach (var (k, v) in snap.LocalRefs) _localRefs[k] = v.ToList();
    }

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
        IEnumerable<ExternalPlaceRef>? refs = null,
        Guid? parentPlaceGuid = null, PlaceAddress? address = null,
        string? originalWording = null, PlacePrivacy privacy = PlacePrivacy.Public,
        IEnumerable<PlaceMediaRef>? media = null)
    {
        var juris = jurisdictions?.ToList() ?? [];
        if (county is not null || state is not null || country is not null)
            juris.Add(new JurisdictionPeriod(county, state, country, Source: source));
        var place = new Place(guid ?? Guid.NewGuid(), name, kind, PlaceLayer.Local,
            lat, lon, names?.ToList() ?? [], juris, refs?.ToList() ?? [], source)
        {
            ParentPlaceGuid = parentPlaceGuid, Address = address,
            OriginalWording = originalWording, Privacy = privacy,
            MediaRefs = media?.ToList() ?? [],
        };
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

    // ---- containers --------------------------------------------------
    public IReadOnlyList<Place> Children(Guid parentGuid) => All
        .Where(p => p.ParentPlaceGuid == parentGuid)
        .OrderBy(p => p.Kind).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>Container ancestors, outermost first. Cycle-safe.</summary>
    public IReadOnlyList<Place> ContainerPath(Guid guid)
    {
        var path = new List<Place>(); var seen = new HashSet<Guid>();
        var cur = ByGuid(guid);
        while (cur?.ParentPlaceGuid is { } parent && seen.Add(parent))
        {
            cur = ByGuid(parent);
            if (cur is null) break;
            path.Insert(0, cur);
        }
        return path;
    }

    public IReadOnlyList<Place> Descendants(Guid guid)
    {
        var result = new List<Place>(); var seen = new HashSet<Guid> { guid };
        var queue = new Queue<Guid>([guid]);
        while (queue.Count > 0)
            foreach (var child in Children(queue.Dequeue()))
                if (seen.Add(child.Guid)) { result.Add(child); queue.Enqueue(child.Guid); }
        return result;
    }

    /// <summary>Open a place (person-card link target): container view
    /// with path, children/descendants and survey/map/photo media.
    /// Private media/address masked unless released.</summary>
    public PlaceContainerView? Open(Guid guid, bool releasePrivate = false)
    {
        var place = ByGuid(guid);
        if (place is null) return null;
        if (!releasePrivate && place.Address is { IsPrivate: true } a)
            place = place with { Address = a.Redacted() };
        return new PlaceContainerView(place, ContainerPath(guid),
            Children(guid), Descendants(guid),
            place.Media.Where(m => releasePrivate
                || m.Privacy == PlacePrivacy.Public).ToList());
    }

    public PlaceContainerView? OpenLink(PersonPlaceLink link, bool releasePrivate = false)
        => Open(link.PlaceGuid, releasePrivate);

    /// <summary>Full display: container path + name + jurisdiction chain.
    /// Address is NOT part of the chain; see Address.Display.</summary>
    public string FormatFull(Guid guid, int? year = null)
    {
        var place = ByGuid(guid);
        if (place is null) return "";
        var path = ContainerPath(guid);
        if (path.Count == 0) return place.Format(year);
        var root = path[0];
        var chain = string.Join(" > ", path.Select(p => p.NameAsOf(year))
            .Concat([place.NameAsOf(year)]));
        var juris = root.Format(year);
        return juris.StartsWith(root.NameAsOf(year), StringComparison.Ordinal)
            ? chain + juris[root.NameAsOf(year).Length..]
            : chain + ", " + juris;
    }

    /// <summary>Container integrity: missing parents, cycles, self-parent.</summary>
    public IReadOnlyList<string> ValidateContainers()
    {
        var issues = new List<string>();
        foreach (var p in All)
        {
            if (p.ParentPlaceGuid is not { } parent) continue;
            if (parent == p.Guid) issues.Add($"{p.Name} ({p.Guid}): parent is itself");
            else if (ByGuid(parent) is null)
                issues.Add($"{p.Name} ({p.Guid}): container parent {parent} missing");
            var seen = new HashSet<Guid> { p.Guid }; var cur = p;
            while (cur.ParentPlaceGuid is { } next)
            {
                if (!seen.Add(next)) { issues.Add($"{p.Name} ({p.Guid}): container cycle"); break; }
                cur = ByGuid(next); if (cur is null) break;
            }
        }
        return issues;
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
