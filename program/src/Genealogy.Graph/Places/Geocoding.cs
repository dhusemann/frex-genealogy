// Geocoding (2026-12-31): offline / user-supplied providers first
// (GeoNames download, GNIS, local reference base). No address is
// ever sent to a network service by this code; a future online
// provider must be explicitly chosen per batch and must never
// receive a living-private address. Bulk flow is preview -> approve
// per GUID -> apply; existing coordinates are never silently
// overwritten, and every applied coordinate lands as a
// CoordinateAssertion (source/date/precision) under the conclusion.
namespace Genealogy.Graph.Places;

public sealed record GeocodeCandidate(
    Guid PlaceGuid, string PlaceName, double Latitude, double Longitude,
    CoordinatePrecision Precision, string Provider, string? ProviderId,
    int Score, IReadOnlyList<string> Reasons, bool WouldOverwrite,
    double? CurrentLatitude, double? CurrentLongitude, bool PrivatePlace);

public sealed record GeocodePreview(IReadOnlyList<GeocodeCandidate> Candidates)
{
    public int Overwrites => Candidates.Count(c => c.WouldOverwrite);
}

public sealed record GeocodeApplyReport(
    int Applied, int HeldOverwrite, int HeldUnapproved, int Skipped);

/// <summary>Offline geocode source: rows the user supplied.</summary>
public interface IGeocodeProvider
{
    string Name { get; }
    IEnumerable<Place> Rows { get; }
}

public sealed class GeoNamesGeocodeProvider : IGeocodeProvider
{
    public string Name => "GeoNames (offline, CC BY 4.0)";
    public IEnumerable<Place> Rows { get; }
    public GeoNamesGeocodeProvider(TextReader tsv,
        IReadOnlyDictionary<string, string>? admin1 = null,
        IReadOnlyDictionary<string, string>? admin2 = null)
        => Rows = PlaceImporters.ParseGeoNames(tsv, admin1, admin2);
}

public sealed class GnisGeocodeProvider : IGeocodeProvider
{
    public string Name => "GNIS (offline, public domain)";
    public IEnumerable<Place> Rows { get; }
    public GnisGeocodeProvider(TextReader pipe)
        => Rows = PlaceImporters.ParseGnis(pipe);
}

/// <summary>Geocode from reference rows already in the database.</summary>
public sealed class ReferenceBaseGeocodeProvider(PlaceDatabase db) : IGeocodeProvider
{
    public string Name => "local reference base";
    public IEnumerable<Place> Rows => db.All.Where(p =>
        p.Layer == PlaceLayer.Reference && p.Latitude is not null);
}

public static class Geocoding
{
    /// <summary>Bulk preview: best offline candidate per place lacking
    /// coordinates (or all, with includeExisting). Writes nothing.
    /// Private places are flagged; their address is never used as a
    /// query — matching is by place name + jurisdiction only.</summary>
    public static GeocodePreview Preview(PlaceDatabase db,
        IGeocodeProvider provider, bool includeExisting = false,
        int minScore = 60)
    {
        var rows = provider.Rows
            .Where(r => r.Latitude is not null && r.Longitude is not null).ToList();
        var byRef = new Dictionary<string, Place>();
        var byName = new Dictionary<string, List<Place>>();
        foreach (var row in rows)
        {
            foreach (var r in row.Refs)
                byRef[$"{r.System}:{r.Id.ToLowerInvariant()}"] = row;
            var key = PlaceDatabase.Normalize(row.Name);
            (byName.TryGetValue(key, out var l) ? l : byName[key] = []).Add(row);
            foreach (var alt in row.Names)
            {
                var ak = PlaceDatabase.Normalize(alt.Name);
                (byName.TryGetValue(ak, out var al) ? al : byName[ak] = []).Add(row);
            }
        }

        var candidates = new List<GeocodeCandidate>();
        foreach (var place in db.All.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase))
        {
            var hasCoords = place.Latitude is not null && place.Longitude is not null;
            if (hasCoords && !includeExisting) continue;

            Place? best = null; var bestScore = -1; var reasons = new List<string>();
            // Exact upstream-id match wins outright.
            foreach (var r in place.Refs)
                if (byRef.TryGetValue($"{r.System}:{r.Id.ToLowerInvariant()}", out var exact))
                { best = exact; bestScore = 100; reasons = [$"upstream id {r.System}:{r.Id}"]; break; }

            if (best is null
                && byName.TryGetValue(PlaceDatabase.Normalize(place.Name), out var named))
                foreach (var row in named)
                {
                    var score = 60; var why = new List<string> { "same name" };
                    var jp = place.JurisdictionAsOf(null);
                    var jr = row.JurisdictionAsOf(null);
                    if (jp?.County is not null && Place.StripCounty(jp.County)
                            .Equals(Place.StripCounty(jr?.County ?? ""),
                                StringComparison.OrdinalIgnoreCase))
                    { score += 20; why.Add($"same county {jp.County}"); }
                    if (jp?.State is not null && jp.State.Equals(jr?.State,
                            StringComparison.OrdinalIgnoreCase))
                    { score += 10; why.Add($"same state {jp.State}"); }
                    if (place.Kind == row.Kind) { score += 5; why.Add($"same kind {place.Kind}"); }
                    if (score > bestScore) { best = row; bestScore = score; reasons = why; }
                }

            if (best is null || bestScore < minScore) continue;
            if (best.Guid == place.Guid && hasCoords) continue; // itself
            candidates.Add(new GeocodeCandidate(
                place.Guid, place.Name, best.Latitude!.Value, best.Longitude!.Value,
                PrecisionFor(best.Kind), provider.Name,
                best.Refs.FirstOrDefault()?.Id,
                Math.Min(bestScore, 100), reasons,
                WouldOverwrite: hasCoords
                    && (Math.Abs(place.Latitude!.Value - best.Latitude.Value) > 1e-9
                        || Math.Abs(place.Longitude!.Value - best.Longitude.Value) > 1e-9),
                place.Latitude, place.Longitude,
                PrivatePlace: place.Privacy == PlacePrivacy.LivingPrivate
                    || place.Address is { IsPrivate: true }));
        }
        return new GeocodePreview(candidates);
    }

    /// <summary>Apply only approved GUIDs. Overwriting existing
    /// coordinates additionally requires the GUID in
    /// <paramref name="approvedOverwriteGuids"/> — no blanket approval.
    /// Applied coordinates append a CoordinateAssertion; prior
    /// assertions are kept.</summary>
    public static GeocodeApplyReport Apply(PlaceDatabase db,
        GeocodePreview preview, IReadOnlySet<Guid> approvedGuids,
        IReadOnlySet<Guid>? approvedOverwriteGuids = null,
        string? assertedBy = null)
    {
        int applied = 0, heldOverwrite = 0, heldUnapproved = 0, skipped = 0;
        foreach (var c in preview.Candidates)
        {
            if (!approvedGuids.Contains(c.PlaceGuid)) { heldUnapproved++; continue; }
            if (c.WouldOverwrite
                && approvedOverwriteGuids?.Contains(c.PlaceGuid) != true)
            { heldOverwrite++; continue; }
            var place = db.ByGuid(c.PlaceGuid);
            if (place is null) { skipped++; continue; }
            var assertion = new CoordinateAssertion(
                c.Latitude, c.Longitude, c.Precision,
                Source: $"{c.Provider} via bulk geocode preview",
                AssertedAt: DateTimeOffset.UtcNow, AssertedBy: assertedBy,
                Confidence: c.Score / 100.0,
                Provider: c.Provider, ProviderId: c.ProviderId);
            db.Replace(place with
            {
                Latitude = c.Latitude, Longitude = c.Longitude,
                CoordinateAssertions = place.Coordinates.Append(assertion).ToList(),
            });
            applied++;
        }
        return new GeocodeApplyReport(applied, heldOverwrite, heldUnapproved, skipped);
    }

    private static CoordinatePrecision PrecisionFor(PlaceKind kind) => kind switch
    {
        PlaceKind.Plot or PlaceKind.Lot => CoordinatePrecision.Exact,
        PlaceKind.Cemetery or PlaceKind.Church or PlaceKind.Hospital
            or PlaceKind.Farm or PlaceKind.School or PlaceKind.Building
            => CoordinatePrecision.Address,
        PlaceKind.City or PlaceKind.Town or PlaceKind.Village
            => CoordinatePrecision.Place,
        PlaceKind.Township => CoordinatePrecision.Locality,
        PlaceKind.County => CoordinatePrecision.County,
        PlaceKind.State => CoordinatePrecision.State,
        PlaceKind.Country => CoordinatePrecision.Country,
        _ => CoordinatePrecision.Unknown,
    };
}
