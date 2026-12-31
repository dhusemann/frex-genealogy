// FREX place sharing (project author, 2026-12-31): place records as
// JSONL — local additions only, or full. GUIDs permanent, source +
// license per record, upstream ids (GeoNames/GNIS/Getty/FamilySearch)
// carried as crossrefs, tombstones propagate erasure. Import is
// preview-first: conflicts against local places are listed and
// NEVER overwrite local without explicit approval per GUID.
using System.Text;
using System.Text.Json;

namespace Genealogy.Graph.Places;

public enum FrexPlaceScope { LocalOnly, Full }
public enum FrexPlaceAction { New, UpdateReference, ConflictLocal, Tombstone, SkipTombstoned, Invalid }

public sealed record FrexPlacePreviewItem(
    FrexPlaceAction Action, Guid Guid, string Name, string Detail, Place? Incoming = null,
    PlaceTombstone? Tombstone = null);

public sealed record FrexPlacePreview(
    IReadOnlyList<FrexPlacePreviewItem> Items)
{
    public int CountOf(FrexPlaceAction a) => Items.Count(i => i.Action == a);
    public bool HasConflicts => Items.Any(i => i.Action == FrexPlaceAction.ConflictLocal);
}

public sealed record FrexPlaceApplyReport(
    int Added, int Updated, int Tombstoned, int ConflictsHeld, int Skipped);

public static class FrexPlaces
{
    public const string Profile = "places";

    public static string LicenseFor(Place p) => p.Layer == PlaceLayer.Local
        ? "local additions: sharer's terms, source cited per record"
        : p.Source?.Contains("GeoNames") == true ? "CC BY 4.0 (GeoNames)"
        : p.Source?.Contains("GNIS") == true ? "public domain (USGS GNIS)"
        : "upstream terms; ids only for Getty/FamilySearch";

    public static string ExportJsonl(PlaceDatabase db, FrexPlaceScope scope,
        string? exportedBy = null, bool includePrivateAddresses = false)
    {
        var sb = new StringBuilder();
        sb.AppendLine(JsonSerializer.Serialize(new
        {
            frex = "0.2", profile = Profile, scope = scope.ToString(),
            exportedAt = DateTimeOffset.UtcNow, exportedBy,
            note = "Place GUIDs permanent. Local overlay never overwritten without approval. Tombstones propagate erasure.",
        }));
        foreach (var p in db.All.Where(p => scope == FrexPlaceScope.Full
                     || p.Layer == PlaceLayer.Local).OrderBy(p => p.Name))
            sb.AppendLine(JsonSerializer.Serialize(new
            {
                type = "place",
                guid = p.Guid,
                name = p.Name,
                kind = p.Kind.ToString(),
                layer = p.Layer.ToString(),
                // Living-private coordinates masked unless released.
                latitude = p.DisplayCoordinates(includePrivateAddresses).Lat,
                longitude = p.DisplayCoordinates(includePrivateAddresses).Lon,
                coordinateAssertions = p.Coordinates
                    .Where(_ => includePrivateAddresses
                        || p.Privacy != PlacePrivacy.LivingPrivate)
                    .Select(c => new
                    {
                        latitude = c.Latitude, longitude = c.Longitude,
                        precision = c.Precision.ToString(), source = c.Source,
                        assertedAt = c.AssertedAt, assertedBy = c.AssertedBy,
                        confidence = c.Confidence, provider = c.Provider,
                        providerId = c.ProviderId,
                    }),
                alternateNames = p.Names.Select(n => new
                { name = n.Name, fromYear = n.FromYear, toYear = n.ToYear, language = n.Language, source = n.Source }),
                jurisdictions = p.JurisdictionList.Select(j => new
                {
                    county = j.County, state = j.State, country = j.Country,
                    fromYear = j.FromYear, toYear = j.ToYear, source = j.Source,
                    countyPlaceGuid = j.CountyPlaceGuid,
                }),
                upstreamIds = p.Refs.Select(r => new { system = r.System.ToString(), id = r.Id }),
                source = p.Source,
                license = LicenseFor(p),
                note = p.Note,
                parentPlaceGuid = p.ParentPlaceGuid,
                originalWording = !includePrivateAddresses
                    && p.Address is { IsPrivate: true } ? null : p.OriginalWording,
                privacy = p.Privacy.ToString(),
                // Address separate from name/chain; private (living)
                // addresses redacted unless explicitly released.
                address = p.Address is null ? null : new
                {
                    street = includePrivateAddresses || !p.Address.IsPrivate ? p.Address.Street : null,
                    unit = includePrivateAddresses || !p.Address.IsPrivate ? p.Address.Unit : null,
                    postalCode = includePrivateAddresses || !p.Address.IsPrivate ? p.Address.PostalCode : null,
                    original = includePrivateAddresses || !p.Address.IsPrivate ? p.Address.Original : null,
                    privacy = p.Address.Privacy.ToString(),
                    fromYear = p.Address.FromYear, toYear = p.Address.ToYear,
                    source = p.Address.Source,
                    redacted = p.Address.IsPrivate && !includePrivateAddresses,
                },
                media = p.Media
                    .Where(m => includePrivateAddresses || m.Privacy == PlacePrivacy.Public)
                    .Select(m => new { kind = m.Kind.ToString(), uri = m.Uri,
                        title = m.Title, source = m.Source, privacy = m.Privacy.ToString() }),
            }));
        foreach (var t in db.Tombstones)
            sb.AppendLine(JsonSerializer.Serialize(new
            {
                type = "tombstone", guid = t.Guid, reason = t.Reason,
                deletedAt = t.DeletedAt, deletedBy = t.DeletedBy,
            }));
        return sb.ToString();
    }

    /// <summary>Preview only — writes nothing. Conflicts named per GUID.</summary>
    public static FrexPlacePreview PreviewImport(PlaceDatabase db, string jsonl)
    {
        var items = new List<FrexPlacePreviewItem>();
        foreach (var line in jsonl.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            JsonDocument doc;
            try { doc = JsonDocument.Parse(line); }
            catch { items.Add(new(FrexPlaceAction.Invalid, Guid.Empty, "", "unparseable JSON line")); continue; }
            using (doc)
            {
                var root = doc.RootElement;
                var type = Get(root, "type");
                if (type is null) continue; // header
                if (!Guid.TryParse(Get(root, "guid"), out var guid))
                { items.Add(new(FrexPlaceAction.Invalid, Guid.Empty, "", "missing/invalid guid")); continue; }
                if (type == "tombstone")
                {
                    var existing = db.ByGuid(guid);
                    items.Add(new(
                        existing is { Layer: PlaceLayer.Local }
                            ? FrexPlaceAction.ConflictLocal : FrexPlaceAction.Tombstone,
                        guid, existing?.Name ?? "(unknown)",
                        existing is { Layer: PlaceLayer.Local }
                            ? "tombstone would delete a LOCAL place — approval required"
                            : "tombstone propagates erasure",
                        Tombstone: new PlaceTombstone(guid, Get(root, "reason") ?? "",
                            DateTimeOffset.TryParse(Get(root, "deletedAt"), out var at) ? at : DateTimeOffset.UtcNow,
                            Get(root, "deletedBy"))));
                    continue;
                }
                if (type != "place") continue;
                var incoming = ParsePlace(root, guid);
                if (incoming is null)
                { items.Add(new(FrexPlaceAction.Invalid, guid, "", "place record missing name")); continue; }
                if (db.IsTombstoned(guid))
                { items.Add(new(FrexPlaceAction.SkipTombstoned, guid, incoming.Name,
                    "GUID tombstoned here; not resurrected", incoming)); continue; }
                var current = db.ByGuid(guid)
                    ?? incoming.Refs.Select(r => db.ByExternalRef(r.System, r.Id))
                        .FirstOrDefault(p => p is not null);
                if (current is null)
                    items.Add(new(FrexPlaceAction.New, guid, incoming.Name, "new place", incoming));
                else if (current.Layer == PlaceLayer.Local)
                    items.Add(new(FrexPlaceAction.ConflictLocal, current.Guid, incoming.Name,
                        $"would overwrite LOCAL '{current.Name}' — held without approval",
                        incoming with { Guid = current.Guid }));
                else
                    items.Add(new(FrexPlaceAction.UpdateReference, current.Guid, incoming.Name,
                        "reference row update; local annotations preserved",
                        incoming with { Guid = current.Guid }));
            }
        }
        return new FrexPlacePreview(items);
    }

    /// <summary>
    /// Apply a preview. ConflictLocal items apply ONLY for GUIDs in
    /// <paramref name="approvedConflictGuids"/> — no blanket overwrite.
    /// </summary>
    public static FrexPlaceApplyReport ApplyImport(PlaceDatabase db, FrexPlacePreview preview,
        IReadOnlySet<Guid>? approvedConflictGuids = null)
    {
        int added = 0, updated = 0, tombstoned = 0, held = 0, skipped = 0;
        foreach (var item in preview.Items)
        {
            switch (item.Action)
            {
                case FrexPlaceAction.New when item.Incoming is not null:
                    db.PutImported(item.Incoming); added++; break;
                case FrexPlaceAction.UpdateReference when item.Incoming is not null:
                    db.PutImported(item.Incoming with { Layer = PlaceLayer.Reference }); updated++; break;
                case FrexPlaceAction.Tombstone when item.Tombstone is not null:
                    db.AddTombstone(item.Tombstone); tombstoned++; break;
                case FrexPlaceAction.ConflictLocal
                    when approvedConflictGuids?.Contains(item.Guid) == true:
                    if (item.Tombstone is not null) { db.AddTombstone(item.Tombstone); tombstoned++; }
                    else if (item.Incoming is not null) { db.PutImported(item.Incoming); updated++; }
                    break;
                case FrexPlaceAction.ConflictLocal:
                    held++; break; // local preserved, exactly as promised
                default:
                    skipped++; break;
            }
        }
        return new FrexPlaceApplyReport(added, updated, tombstoned, held, skipped);
    }

    private static Place? ParsePlace(JsonElement root, Guid guid)
    {
        var name = Get(root, "name");
        if (string.IsNullOrWhiteSpace(name)) return null;
        var names = new List<PlaceName>();
        if (root.TryGetProperty("alternateNames", out var alts))
            foreach (var a in alts.EnumerateArray())
                names.Add(new PlaceName(Get(a, "name") ?? "", GetInt(a, "fromYear"),
                    GetInt(a, "toYear"), Get(a, "language"), Get(a, "source")));
        var juris = new List<JurisdictionPeriod>();
        if (root.TryGetProperty("jurisdictions", out var js))
            foreach (var j in js.EnumerateArray())
                juris.Add(new JurisdictionPeriod(Get(j, "county"), Get(j, "state"),
                    Get(j, "country"), GetInt(j, "fromYear"), GetInt(j, "toYear"),
                    Get(j, "source"),
                    Guid.TryParse(Get(j, "countyPlaceGuid"), out var cg) ? cg : null));
        var refs = new List<ExternalPlaceRef>();
        if (root.TryGetProperty("upstreamIds", out var ups))
            foreach (var u in ups.EnumerateArray())
                if (Enum.TryParse<ExternalPlaceSystem>(Get(u, "system"), true, out var sys)
                    && Get(u, "id") is { } id)
                    refs.Add(new ExternalPlaceRef(sys, id));
        PlaceAddress? address = null;
        if (root.TryGetProperty("address", out var ad) && ad.ValueKind == JsonValueKind.Object)
            address = new PlaceAddress(Get(ad, "street"), Get(ad, "unit"),
                Get(ad, "postalCode"), Get(ad, "original"),
                Enum.TryParse<PlacePrivacy>(Get(ad, "privacy"), true, out var ap)
                    ? ap : PlacePrivacy.LivingPrivate,
                GetInt(ad, "fromYear"), GetInt(ad, "toYear"), Get(ad, "source"));
        var coords = new List<CoordinateAssertion>();
        if (root.TryGetProperty("coordinateAssertions", out var cas)
            && cas.ValueKind == JsonValueKind.Array)
            foreach (var c in cas.EnumerateArray())
                if (GetDouble(c, "latitude") is { } cla
                    && GetDouble(c, "longitude") is { } clo)
                    coords.Add(new CoordinateAssertion(cla, clo,
                        Enum.TryParse<CoordinatePrecision>(Get(c, "precision"), true, out var cp)
                            ? cp : CoordinatePrecision.Unknown,
                        Get(c, "source"),
                        DateTimeOffset.TryParse(Get(c, "assertedAt"), out var cat) ? cat : null,
                        Get(c, "assertedBy"),
                        GetDouble(c, "confidence") ?? 0.8,
                        Get(c, "provider"), Get(c, "providerId")));
        var media = new List<PlaceMediaRef>();
        if (root.TryGetProperty("media", out var ms) && ms.ValueKind == JsonValueKind.Array)
            foreach (var m in ms.EnumerateArray())
                if (Get(m, "uri") is { } uri)
                    media.Add(new PlaceMediaRef(
                        Enum.TryParse<PlaceMediaKind>(Get(m, "kind"), true, out var mk)
                            ? mk : PlaceMediaKind.Other,
                        uri, Get(m, "title"), Get(m, "source"),
                        Enum.TryParse<PlacePrivacy>(Get(m, "privacy"), true, out var mp)
                            ? mp : PlacePrivacy.Public));
        return new Place(guid, name,
            Enum.TryParse<PlaceKind>(Get(root, "kind"), true, out var kind) ? kind : PlaceKind.Other,
            Enum.TryParse<PlaceLayer>(Get(root, "layer"), true, out var layer) ? layer : PlaceLayer.Local,
            GetDouble(root, "latitude"), GetDouble(root, "longitude"),
            names, juris, refs, Get(root, "source"), Get(root, "note"))
        {
            ParentPlaceGuid = Guid.TryParse(Get(root, "parentPlaceGuid"), out var pg) ? pg : null,
            OriginalWording = Get(root, "originalWording"),
            Privacy = Enum.TryParse<PlacePrivacy>(Get(root, "privacy"), true, out var pp)
                ? pp : PlacePrivacy.Public,
            Address = address, MediaRefs = media, CoordinateAssertions = coords,
        };
    }

    private static string? Get(JsonElement e, string name)
        => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() : null;
    private static int? GetInt(JsonElement e, string name)
        => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number
            && v.TryGetInt32(out var i) ? i : null;
    private static double? GetDouble(JsonElement e, string name)
        => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number
            && v.TryGetDouble(out var d) ? d : null;
}
