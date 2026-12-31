// DNA-to-tree builder (project author, 2026-12-28), Working Tree — Match Only rules:
// BLIND. The engine sees kit names/GUIDs and match observations only. It has
// no input for an existing tree and never pre-knows a placement. Everything
// it produces is a proposal; placed != accepted until project author reviews it.
namespace Genealogy.Dna.TreeBuilder;

public enum DnaService { Unknown, Ancestry, MyHeritage, FamilyTreeDna, TwentyThreeAndMe, Gedmatch }

/// <summary>A tested kit, keyed by GUID. Display name is the kit name only;
/// same name + different GUID = different kits, never merged by name.</summary>
public sealed record KitObservation(
    Guid KitId,
    string KitName,
    DnaService Service = DnaService.Unknown,
    bool IsHomeKit = false);

/// <summary>One observed match between two kits (either direction).</summary>
public sealed record MatchObservation(
    Guid KitAId,
    Guid KitBId,
    double SharedCentimorgans,
    int SegmentCount,
    DnaService Service = DnaService.Unknown,
    double? LongestSegmentCentimorgans = null)
{
    public bool Involves(Guid kitId) => KitAId == kitId || KitBId == kitId;
    public Guid Other(Guid kitId) => KitAId == kitId ? KitBId
        : KitBId == kitId ? KitAId
        : throw new ArgumentException("Kit is not part of this match.", nameof(kitId));
}

/// <summary>Shared-match observation: KitA and KitB appear on each other's
/// shared-match list (both match a common kit, usually home).</summary>
public sealed record SharedMatchObservation(
    Guid KitAId,
    Guid KitBId,
    double? SharedCentimorgans = null,
    int? SegmentCount = null);

public sealed record DnaObservationSet(
    IReadOnlyList<KitObservation> Kits,
    IReadOnlyList<MatchObservation> Matches,
    IReadOnlyList<SharedMatchObservation> SharedMatches)
{
    public KitObservation? Kit(Guid id) => Kits.FirstOrDefault(k => k.KitId == id);
    public string NameOf(Guid id) => Kit(id)?.KitName ?? id.ToString("D")[..8];

    /// <summary>Best (highest cM) observation for a kit pair, any service.</summary>
    public MatchObservation? BestMatch(Guid a, Guid b) => Matches
        .Where(m => (m.KitAId == a && m.KitBId == b) || (m.KitAId == b && m.KitBId == a))
        .OrderByDescending(m => m.SharedCentimorgans).FirstOrDefault();

    /// <summary>Kits observed matching BOTH a and b (shared matches).</summary>
    public IReadOnlyList<Guid> SharedMatchKits(Guid a, Guid b)
    {
        var withA = Matches.Where(m => m.Involves(a)).Select(m => m.Other(a)).ToHashSet();
        var withB = Matches.Where(m => m.Involves(b)).Select(m => m.Other(b)).ToHashSet();
        withA.IntersectWith(withB);
        withA.Remove(a); withA.Remove(b);
        // Explicit shared-match observations count too.
        foreach (var s in SharedMatches)
        {
            if (s.KitAId == a && s.KitBId != b) withA.Add(s.KitBId);
            if (s.KitBId == a && s.KitAId != b) withA.Add(s.KitAId);
        }
        return withA.OrderBy(g => g.ToString("D"), StringComparer.Ordinal).ToList();
    }
}

/// <summary>CSV import. Matches: kit_guid,kit_name,match_guid,match_name,
/// shared_cm,segments[,service[,longest_cm]]. Shared: kit_guid,shared_guid
/// [,shared_cm,segments]. Header row required; GUIDs are the key.</summary>
public static class DnaCsvImporter
{
    public static DnaObservationSet ImportMatches(string csv, Guid? homeKitId = null)
    {
        var kits = new Dictionary<Guid, KitObservation>();
        var matches = new List<MatchObservation>();
        foreach (var row in Rows(csv))
        {
            var a = Guid.Parse(Get(row, "kit_guid"));
            var b = Guid.Parse(Get(row, "match_guid"));
            AddKit(kits, a, Get(row, "kit_name", a.ToString("D")[..8]), homeKitId);
            AddKit(kits, b, Get(row, "match_name", b.ToString("D")[..8]), homeKitId);
            matches.Add(new MatchObservation(a, b,
                double.Parse(Get(row, "shared_cm"), System.Globalization.CultureInfo.InvariantCulture),
                int.Parse(Get(row, "segments", "0"), System.Globalization.CultureInfo.InvariantCulture),
                ParseService(Get(row, "service", "")),
                TryDouble(Get(row, "longest_cm", ""))));
        }
        return new DnaObservationSet(kits.Values.ToList(), matches, []);
    }

    public static DnaObservationSet WithSharedMatches(DnaObservationSet set, string csv)
    {
        var shared = new List<SharedMatchObservation>(set.SharedMatches);
        foreach (var row in Rows(csv))
        {
            shared.Add(new SharedMatchObservation(
                Guid.Parse(Get(row, "kit_guid")), Guid.Parse(Get(row, "shared_guid")),
                TryDouble(Get(row, "shared_cm", "")),
                int.TryParse(Get(row, "segments", ""), out var s) ? s : null));
        }
        return set with { SharedMatches = shared };
    }

    private static void AddKit(Dictionary<Guid, KitObservation> kits, Guid id, string name, Guid? home)
    {
        // First name seen wins; a later same-GUID row never renames, and a
        // same-name different-GUID kit stays a separate kit.
        kits.TryAdd(id, new KitObservation(id, name, IsHomeKit: home == id));
    }

    private static DnaService ParseService(string s) => s.Trim().ToLowerInvariant() switch
    {
        "ancestry" => DnaService.Ancestry,
        "myheritage" => DnaService.MyHeritage,
        "ftdna" or "familytreedna" or "family tree dna" => DnaService.FamilyTreeDna,
        "23andme" => DnaService.TwentyThreeAndMe,
        "gedmatch" => DnaService.Gedmatch,
        _ => DnaService.Unknown,
    };

    private static double? TryDouble(string s) =>
        double.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : null;

    private static string Get(IReadOnlyDictionary<string, string> row, string key, string fallback = "") =>
        row.TryGetValue(key, out var v) && v.Length > 0 ? v : fallback;

    private static IEnumerable<Dictionary<string, string>> Rows(string csv)
    {
        var lines = csv.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(l => !l.StartsWith('#')).ToList();
        if (lines.Count < 2) yield break;
        var headers = Split(lines[0]).Select(h => h.Trim().ToLowerInvariant()).ToList();
        foreach (var line in lines.Skip(1))
        {
            var cells = Split(line);
            var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < headers.Count && i < cells.Count; i++) row[headers[i]] = cells[i].Trim();
            yield return row;
        }
    }

    // Minimal CSV split with double-quote support (kit names may contain commas).
    private static List<string> Split(string line)
    {
        var cells = new List<string>(); var cell = new System.Text.StringBuilder(); var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (quoted && ch == '"' && i + 1 < line.Length && line[i + 1] == '"') { cell.Append('"'); i++; }
            else if (ch == '"') quoted = !quoted;
            else if (ch == ',' && !quoted) { cells.Add(cell.ToString()); cell.Clear(); }
            else cell.Append(ch);
        }
        cells.Add(cell.ToString());
        return cells;
    }
}
