// FAN cluster research (Friends, Associates/acquaintances, Neighbors)
// and cemetery support (project author, 2026-12-31): "Cemetery is the
// ultimate one" — plot adjacency, same lot/section, shared monument
// and sexton records feed the FAN cluster and the workbench.
namespace Genealogy.Graph.Workbench;

public enum FanRelation { Friend, Associate, Neighbor, CemeteryNeighbor, Witness, Bondsman, HouseholdMember }

public sealed record FanLink(
    string PersonId, string OtherPersonId, string OtherName, FanRelation Relation,
    string Place, int? FromYear, int? ToYear, string Evidence, double Confidence)
{
    /// <summary>Place-database GUID; typed Place string is display fallback.</summary>
    public Guid? PlaceGuid { get; init; }
    public bool Overlaps(int year) => (FromYear is null || FromYear <= year) && (ToYear is null || ToYear >= year);
}

public sealed class FanCluster
{
    private readonly List<FanLink> _links = [];
    public IReadOnlyList<FanLink> Links => _links;
    public void Add(FanLink link) => _links.Add(link);
    public void AddRange(IEnumerable<FanLink> links) => _links.AddRange(links);

    /// <summary>Cluster around a person, optionally one place/time.</summary>
    public IReadOnlyList<FanLink> Cluster(string personId, string? place = null, int? year = null, Guid? placeGuid = null)
        => _links.Where(l => l.PersonId == personId
                && (placeGuid is null || l.PlaceGuid == placeGuid)
                && (place is null || l.Place.Contains(place, StringComparison.OrdinalIgnoreCase))
                && (year is null || l.Overlaps(year.Value)))
            .OrderByDescending(l => l.Confidence).ToList();

    /// <summary>Repeated surnames in the cluster — migration/marriage signal.</summary>
    public IReadOnlyList<(string Surname, int Count)> SurnameSignals(string personId)
        => _links.Where(l => l.PersonId == personId)
            .Select(l => l.OtherName.Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? "")
            .Where(s => s.Length > 0)
            .GroupBy(s => s, StringComparer.OrdinalIgnoreCase)
            .Select(g => (g.Key, g.Count()))
            .OrderByDescending(x => x.Item2).ToList();

    /// <summary>FAN evidence as workbench assertions for a hypothesis.</summary>
    public IEnumerable<Assertion> AsAssertions(string personId, AssertionPredicate predicate, string hypothesisValue)
        => Cluster(personId).Select(l => Assertion.New(personId, predicate, hypothesisValue,
            $"FAN {l.Relation}: {l.OtherName}, {l.Place} — {l.Evidence}",
            "FAN cluster", l.Relation == FanRelation.CemeteryNeighbor
                ? EvidenceKind.Cemetery : EvidenceKind.FanCluster, l.Confidence));
}

public sealed record Burial(
    string PersonId, string PersonName, string Cemetery, string Section,
    string Lot, int Plot, string? MonumentId, string? SextonRecord,
    string? LotOwner, int? BurialYear)
{
    /// <summary>Cemetery place GUID in the location database.</summary>
    public Guid? CemeteryPlaceGuid { get; init; }
    /// <summary>Plot (container child) GUID: cemetery>section>lot>plot.
    /// Person-card link opens this GUID's container view.</summary>
    public Guid? PlotPlaceGuid { get; init; }
}

public sealed record CemeteryAdjacency(
    Burial A, Burial B, string Basis, double Confidence);

public sealed class CemeteryRegister
{
    private readonly List<Burial> _burials = [];
    public IReadOnlyList<Burial> Burials => _burials;
    public void Add(Burial b) => _burials.Add(b);

    /// <summary>Same lot, shared monument, adjacent plot, same section.</summary>
    public IReadOnlyList<CemeteryAdjacency> Adjacency(string personId)
    {
        var me = _burials.FirstOrDefault(b => b.PersonId == personId);
        if (me is null) return [];
        var result = new List<CemeteryAdjacency>();
        foreach (var other in _burials.Where(b => b.PersonId != personId
                     && (b.Cemetery.Equals(me.Cemetery, StringComparison.OrdinalIgnoreCase)
                         || (me.CemeteryPlaceGuid is not null && b.CemeteryPlaceGuid == me.CemeteryPlaceGuid)
                         || (me.PlotPlaceGuid is not null && b.PlotPlaceGuid == me.PlotPlaceGuid))))
        {
            if (me.MonumentId is not null && me.MonumentId == other.MonumentId)
                result.Add(new(me, other, $"shared monument {me.MonumentId}", 0.95));
            else if (me.Lot == other.Lot && me.Section == other.Section)
                result.Add(new(me, other, $"same lot {me.Lot}, section {me.Section}" +
                    (me.LotOwner is not null ? $", lot owner {me.LotOwner}" : ""), 0.9));
            else if (me.Section == other.Section && Math.Abs(me.Plot - other.Plot) == 1)
                result.Add(new(me, other, $"adjacent plots {me.Plot}/{other.Plot}, section {me.Section}", 0.7));
            else if (me.Section == other.Section)
                result.Add(new(me, other, $"same section {me.Section}", 0.35));
        }
        return result.OrderByDescending(a => a.Confidence).ToList();
    }

    /// <summary>Burials inside a container GUID (cemetery/section/lot/plot).</summary>
    public IReadOnlyList<Burial> InContainer(Guid containerGuid,
        Func<Guid, IReadOnlyList<Guid>> descendantGuids)
    {
        var inside = descendantGuids(containerGuid).Append(containerGuid).ToHashSet();
        return _burials.Where(b =>
            (b.CemeteryPlaceGuid is { } c && inside.Contains(c))
            || (b.PlotPlaceGuid is { } p && inside.Contains(p))).ToList();
    }

    /// <summary>Cemetery adjacency feeds FAN — the ultimate cluster.</summary>
    public IEnumerable<FanLink> ToFanLinks(string personId)
        => Adjacency(personId).Select(a => new FanLink(
            personId, a.B.PersonId, a.B.PersonName, FanRelation.CemeteryNeighbor,
            a.B.Cemetery, a.B.BurialYear, a.B.BurialYear,
            a.Basis + (a.B.SextonRecord is not null ? $"; sexton: {a.B.SextonRecord}" : ""),
            a.Confidence) { PlaceGuid = a.B.CemeteryPlaceGuid });
}
