namespace Genealogy.Graph.Genogram;

/// <summary>DNA status colour (the project author's black/blue/orange): black solid/
/// placed, blue unplaced, orange abnormal cM for the placed relationship.</summary>
public enum GenogramDnaStatus
{
    Solid = 0,     // black
    Unplaced,      // blue
    AbnormalCm,    // orange
}

/// <summary>Kit badge on a genogram symbol. Tested kits carry service +
/// GUID (copyable); reconstructed kits are always marked reconstructed
/// with coverage — never presented as tested.</summary>
public sealed record GenogramKitBadge(
    Guid PersonId,
    Guid KitId,
    string Service,
    bool IsReconstructed = false,
    double? CoveragePercent = null,
    bool IsPrimary = false)
{
    /// <summary>Helix/dot colour by service (standing picture rule).</summary>
    public string ServiceColor => Service.ToLowerInvariant() switch
    {
        "ancestry" => "#1a7f37",        // green
        "myheritage" => "#0e7c86",      // teal
        "gedmatch" => "#d97706",        // orange
        "familytreedna" or "ftdna" => "#2563eb", // blue
        "23andme" => "#db2777",         // pink
        _ => "#6b7280",
    };

    public string Label => IsReconstructed
        ? $"◐ reconstructed{(CoveragePercent is { } c ? $" {c:0}%" : "")}"
        : $"🧬 {Service}";
}

/// <summary>One match shown on the genogram overlay between two displayed
/// people. Expected cM is for the placed relationship to the kit owner;
/// fit verdict compares actual against the expected range.</summary>
public sealed record GenogramMatchOverlay(
    Guid Id,
    Guid PersonA,
    Guid PersonB,
    Guid KitA,
    Guid KitB,
    double SharedCentimorgans,
    int Segments,
    GenogramDnaStatus Status = GenogramDnaStatus.Solid,
    string? PlacedRelationship = null,
    double? ExpectedCmLow = null,
    double? ExpectedCmHigh = null,
    bool IsHalf = false,
    Guid? MrcaPartnerA = null,
    Guid? MrcaPartnerB = null,
    IReadOnlyList<Guid>? PathPersonIds = null,
    int? SharedMatchCount = null,
    string? ClusterId = null)
{
    public string StatusColor => Status switch
    {
        GenogramDnaStatus.Unplaced => "#2563eb",
        GenogramDnaStatus.AbnormalCm => "#ea580c",
        _ => "#111827",
    };

    public string FitVerdict
    {
        get
        {
            if (ExpectedCmLow is not { } lo || ExpectedCmHigh is not { } hi)
                return "no expected range recorded";
            if (SharedCentimorgans < lo)
                return $"below expected {lo:0}–{hi:0} cM";
            if (SharedCentimorgans > hi)
                return $"above expected {lo:0}–{hi:0} cM";
            return $"fits expected {lo:0}–{hi:0} cM";
        }
    }

    public string Label =>
        $"{SharedCentimorgans:0} cM/{Segments} seg" +
        (IsHalf ? " · half" : "") +
        (PlacedRelationship is { Length: > 0 } r ? $" · {r}" : "");
}

/// <summary>DNA layer of a genogram document: kit badges + match overlays
/// + cluster tinting groups. Exchangeable in FREX (see spec §genogram).</summary>
public sealed record GenogramDnaLayer(
    IReadOnlyList<GenogramKitBadge> Kits,
    IReadOnlyList<GenogramMatchOverlay> Matches)
{
    public static GenogramDnaLayer Empty { get; } = new([], []);

    public IReadOnlyList<GenogramKitBadge> KitsFor(Guid personId) =>
        Kits.Where(k => k.PersonId == personId).ToList();

    /// <summary>Matches touching a selected person/kit, for the overlay.</summary>
    public IReadOnlyList<GenogramMatchOverlay> MatchesFor(Guid personId) =>
        Matches.Where(m => m.PersonA == personId || m.PersonB == personId).ToList();

    /// <summary>Cluster tint per person: cluster id of a match touching
    /// them (first wins, deterministic by match id).</summary>
    public IReadOnlyDictionary<Guid, string> ClusterByPerson() =>
        Matches.Where(m => m.ClusterId is { Length: > 0 })
            .OrderBy(m => m.Id)
            .SelectMany(m => new[] { (m.PersonA, m.ClusterId!), (m.PersonB, m.ClusterId!) })
            .GroupBy(x => x.Item1)
            .ToDictionary(g => g.Key, g => g.First().Item2);

    /// <summary>Deterministic tint colour for a cluster id.</summary>
    public static string ClusterColor(string clusterId)
    {
        string[] palette =
            ["#7c3aed", "#0e7c86", "#b45309", "#be185d", "#1d4ed8", "#15803d"];
        var hash = 0;
        foreach (var ch in clusterId) hash = hash * 31 + ch;
        return palette[Math.Abs(hash) % palette.Length];
    }
}
