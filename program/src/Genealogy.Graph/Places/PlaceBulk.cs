// Fast bulk place management (2026-12-31): FTM-style one-at-a-time
// location cleanup is painstakingly slow. Everything here is batch:
// paged search over large lists, dedupe candidates with merge
// preview (nothing merged without explicit approval), batch
// standardize of typed strings, flattened container tree for
// virtualized/keyboard UI. All operations are in-memory scans with
// dictionary indexes — no per-row round trips.
namespace Genealogy.Graph.Places;

public sealed record PlacePage(
    IReadOnlyList<Place> Items, int Total, int Skip, int Take)
{
    public bool HasMore => Skip + Items.Count < Total;
}

public sealed record DedupeCandidate(
    Place A, Place B, int Score, IReadOnlyList<string> Reasons);

public sealed record MergePreview(
    Guid Survivor, Guid Loser, string SurvivorName, string LoserName,
    int ChildrenReparented, int NamesKept, int JurisdictionsKept,
    int RefsKept, IReadOnlyList<string> Warnings);

public sealed record BatchStandardizeItem(
    string Typed, Guid? Guid, string? Standardized, bool Resolved);

public sealed record ContainerTreeRow(
    Place Place, int Depth, int ChildCount, string Path);

public static class PlaceBulk
{
    /// <summary>Paged search for large lists / virtualized UI.
    /// Empty query pages everything, name order.</summary>
    public static PlacePage SearchPaged(PlaceDatabase db, string? query,
        int skip = 0, int take = 100, int? year = null)
    {
        take = Math.Clamp(take, 1, 1000);
        skip = Math.Max(0, skip);
        var all = string.IsNullOrWhiteSpace(query)
            ? db.All.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList()
            : db.Search(query, year, int.MaxValue).ToList();
        return new PlacePage(all.Skip(skip).Take(take).ToList(), all.Count, skip, take);
    }

    /// <summary>Duplicate candidates: same normalized name, or shared
    /// upstream ref, or same name+county. Preview only.</summary>
    public static IReadOnlyList<DedupeCandidate> DedupeCandidates(
        PlaceDatabase db, int minScore = 60, int limit = 200)
    {
        var byName = new Dictionary<string, List<Place>>();
        var byRef = new Dictionary<string, List<Place>>();
        foreach (var p in db.All)
        {
            var key = PlaceDatabase.Normalize(p.Name);
            (byName.TryGetValue(key, out var l) ? l : byName[key] = []).Add(p);
            foreach (var r in p.Refs)
            {
                var rk = $"{r.System}:{r.Id.ToLowerInvariant()}";
                (byRef.TryGetValue(rk, out var rl) ? rl : byRef[rk] = []).Add(p);
            }
        }
        var seen = new HashSet<(Guid, Guid)>();
        var result = new List<DedupeCandidate>();
        void Consider(List<Place> group, int baseScore, string reason)
        {
            for (var i = 0; i < group.Count; i++)
            for (var j = i + 1; j < group.Count; j++)
            {
                var (a, b) = (group[i], group[j]);
                var pair = a.Guid.CompareTo(b.Guid) < 0 ? (a.Guid, b.Guid) : (b.Guid, a.Guid);
                if (!seen.Add(pair)) continue;
                var reasons = new List<string> { reason };
                var score = baseScore;
                var ja = a.JurisdictionAsOf(null); var jb = b.JurisdictionAsOf(null);
                if (ja?.County is not null && ja.County.Equals(jb?.County,
                        StringComparison.OrdinalIgnoreCase))
                { score += 20; reasons.Add($"same county {ja.County}"); }
                if (ja?.State is not null && ja.State.Equals(jb?.State,
                        StringComparison.OrdinalIgnoreCase))
                { score += 10; reasons.Add($"same state {ja.State}"); }
                if (a.Kind == b.Kind) { score += 5; reasons.Add($"same kind {a.Kind}"); }
                if (a.ParentPlaceGuid is not null && a.ParentPlaceGuid == b.ParentPlaceGuid)
                { score += 15; reasons.Add("same container parent"); }
                if (score >= minScore)
                    result.Add(new DedupeCandidate(a, b, Math.Min(score, 100), reasons));
            }
        }
        foreach (var group in byName.Values.Where(g => g.Count > 1))
            Consider(group, 60, "same name");
        foreach (var group in byRef.Values.Where(g => g.Count > 1))
            Consider(group, 90, "shared upstream id");
        return result.OrderByDescending(c => c.Score).Take(limit).ToList();
    }

    public static MergePreview? PreviewMerge(PlaceDatabase db, Guid survivor, Guid loser)
    {
        var s = db.ByGuid(survivor); var l = db.ByGuid(loser);
        if (s is null || l is null || survivor == loser) return null;
        var warnings = new List<string>();
        if (l.Layer == PlaceLayer.Local && s.Layer == PlaceLayer.Reference)
            warnings.Add("loser is LOCAL, survivor reference — local work would fold into reference row");
        if (db.Descendants(loser).Any(p => p.Guid == survivor))
            warnings.Add("survivor is inside loser's container tree — merge would cycle");
        return new MergePreview(survivor, loser, s.Name, l.Name,
            db.Children(loser).Count,
            s.Names.Count + l.Names.Count + 1,
            s.JurisdictionList.Count + l.JurisdictionList.Count,
            s.Refs.Concat(l.Refs).Distinct().Count(), warnings);
    }

    /// <summary>Apply an approved merge: survivor keeps GUID, union of
    /// names (loser name kept as alternate)/jurisdictions/refs/media,
    /// children reparented, loser tombstoned as duplicate.</summary>
    public static bool ApplyMerge(PlaceDatabase db, Guid survivor, Guid loser)
    {
        var preview = PreviewMerge(db, survivor, loser);
        if (preview is null || preview.Warnings.Any(w => w.Contains("cycle"))) return false;
        var s = db.ByGuid(survivor)!; var l = db.ByGuid(loser)!;
        var names = s.Names.Concat(l.Names)
            .Append(new PlaceName(l.Name, Source: $"merged from {loser}"))
            .GroupBy(n => PlaceDatabase.Normalize(n.Name)).Select(g => g.First()).ToList();
        db.PutImported(s with
        {
            AlternateNames = names,
            Jurisdictions = s.JurisdictionList.Concat(l.JurisdictionList).Distinct().ToList(),
            ExternalRefs = s.Refs.Concat(l.Refs).Distinct().ToList(),
            MediaRefs = s.Media.Concat(l.Media).Distinct().ToList(),
            Address = s.Address ?? l.Address,
            OriginalWording = s.OriginalWording ?? l.OriginalWording,
            ParentPlaceGuid = s.ParentPlaceGuid
                ?? (l.ParentPlaceGuid == survivor ? null : l.ParentPlaceGuid),
        });
        foreach (var child in db.Children(loser))
            db.PutImported(child with { ParentPlaceGuid = survivor });
        db.Delete(loser, $"duplicate merged into {survivor}");
        return true;
    }

    /// <summary>Batch standardize typed strings; unresolved stay
    /// strings, no GUID guessed. One pass, dictionary-backed search.</summary>
    public static IReadOnlyList<BatchStandardizeItem> BatchStandardize(
        PlaceDatabase db, IEnumerable<string> typed, int? year = null)
        => typed.Select(t =>
        {
            var hit = db.Standardize(t, year);
            return new BatchStandardizeItem(t, hit?.Place.Guid,
                hit?.Standardized, hit is not null);
        }).ToList();

    /// <summary>Flattened container tree (roots + descendants, depth,
    /// path) for virtualized list + keyboard navigation.</summary>
    public static IReadOnlyList<ContainerTreeRow> ContainerTree(
        PlaceDatabase db, Guid? root = null)
    {
        var rows = new List<ContainerTreeRow>();
        void Walk(Place p, int depth, string path)
        {
            var children = db.Children(p.Guid);
            rows.Add(new ContainerTreeRow(p, depth, children.Count, path));
            foreach (var c in children) Walk(c, depth + 1, path + " > " + c.Name);
        }
        var roots = root is { } r
            ? db.ByGuid(r) is { } rp ? [rp] : []
            : db.All.Where(p => p.ParentPlaceGuid is null
                    || db.ByGuid(p.ParentPlaceGuid.Value) is null)
                .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
        foreach (var p in roots) Walk(p, 0, p.Name);
        return rows;
    }
}
