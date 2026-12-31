using Genealogy.Graph.Edges;
using Genealogy.Graph.Nodes;

namespace Genealogy.Graph.Cypher;

/// <summary>Labels allowed in Cypher patterns.</summary>
public static class CypherSchema
{
    public static readonly IReadOnlySet<string> Labels =
        new HashSet<string>(StringComparer.Ordinal) { "Person", "Kit", "Event", "Segment", "BirthEvent", "Proposal", "Cluster", "Manager" };

    public static readonly IReadOnlySet<string> EdgeTypes =
        new HashSet<string>(StringComparer.Ordinal)
        { "PARENT_OF", "SPOUSE", "WITNESS", "SEGMENT_PASSES_THROUGH", "MATCH_TO", "BORN_IN",
          "PROPOSED_PARENT_OF", "PROPOSED_SPOUSE", "IN_CLUSTER", "PLACEMENT_FOR",
          "TESTED_BY", "HAS_RECONSTRUCTED_KIT", "MANAGES" };

    /// <summary>Schema text handed to the AI layer; keep in sync with the model.</summary>
    public const string Description = """
        Nodes (label: properties):
          Person: id, name, sex, isLiving, birthYear, deathYear
          Kit: id, ownerName, kitName, guid, service, tested (bool),
            reconstructed (bool), isPrimary (bool), control
            (Controlled/MatchOnly), status, personId
            One person may hold several tested Kit nodes (multi-kit across
            Ancestry/MyHeritage/FTDNA/23andMe/GEDmatch); kits are GUID-keyed
            and never merged by name.
          Event: id, type, date, place
          Segment: id, chromosome, startPosition, endPosition, centimorgans
          BirthEvent: id, multiplicity (Single/Twin/Triplet/...), childCount,
            zygosity (Single/Monozygotic/Polyzygotic/Mixed/Unknown), label
        Relationships (directed as stored):
          (Person)-[:PARENT_OF {kind, isBiological, isLegal}]->(Person)
            kind is one of Biological, Adoptive, Foster, Step, LegalGuardian, Unknown.
            DNA inheritance follows Biological only: filter WHERE r.isBiological = true
            (bind the edge, e.g. -[r:PARENT_OF]->). Legal view: WHERE r.isLegal = true.
          (Person)-[:SPOUSE]-(Person)
          (Person)-[:WITNESS {role}]->(Event)
          (Segment)-[:SEGMENT_PASSES_THROUGH]->(Person)
          (Kit)-[:MATCH_TO {sharedCentimorgans, segmentCount}]-(Kit)
          (Person)-[:MATCH_TO {sharedCentimorgans, segmentCount}]-(Person)
          Proposal: id, matchKitName, sharedCentimorgans, segmentCount, confidence,
            tier (PossibleOnly/Plausible/Supported/Strong),
            state (Proposed/PossibleOnly/Placed/NeedsReview/Accepted/Rejected),
            bestRelationship. Placed is NOT accepted until reviewed.
          Cluster: id, memberCount, density, containsHomeKit
          (Person)-[:PROPOSED_PARENT_OF]->(Person)  hypothetical, not a proven link
          (Person)-[:PROPOSED_SPOUSE]-(Person)      hypothetical MRCA couple
          (Kit)-[:IN_CLUSTER]->(Cluster)
          (Proposal)-[:PLACEMENT_FOR]->(Kit)        proposal places this match kit
          (Person)-[:BORN_IN]->(BirthEvent)  siblings share one BirthEvent node;
            identical siblings are in one zygote group (~100% DNA), fraternal ~50%
          (Person)-[:TESTED_BY {service, isPrimary, linkBasis}]->(Kit)
            linkBasis is ExplicitConfirmation or NearIdenticalCmCombination;
            name alone never links a kit to a person.
          Manager: id, name  (account holder supporting kits for many people;
            manager != owner, never assumed)
          (Manager)-[:MANAGES {permission}]->(Kit)
            permission is Controlled, NotesOnly or ViewOnly, per kit.
          (Person)-[:HAS_RECONSTRUCTED_KIT]->(Kit)  virtual kit only,
            reconstructed=true, tested=false; never a TESTED_BY kit.
        Reconstructed kits are virtual (reconstructed=true, tested=false), never tested kits.
        """;
}

public sealed record CypherNode(
    string Id,
    string Label,
    IReadOnlyDictionary<string, object?> Properties)
{
    public object? Property(string name) =>
        name == "id" ? Id
        : Properties.TryGetValue(name, out var value) ? value
        : null;
}

public sealed record CypherEdge(
    string Id,
    string FromId,
    string ToId,
    string Type,
    IReadOnlyDictionary<string, object?> Properties)
{
    public object? Property(string name) =>
        name == "id" ? Id
        : Properties.TryGetValue(name, out var value) ? value
        : null;
}

/// <summary>
/// In-memory property graph the Cypher subset runs over. SQLite remains the
/// master store (design); this is the adjacency projection loaded from it.
/// </summary>
public sealed class CypherGraph
{
    private readonly Dictionary<string, CypherNode> _nodes = new(StringComparer.Ordinal);
    private readonly List<CypherEdge> _edges = [];

    public IReadOnlyCollection<CypherNode> Nodes => _nodes.Values;
    public IReadOnlyList<CypherEdge> Edges => _edges;

    public CypherNode AddNode(string id, string label, params (string Name, object? Value)[] properties)
    {
        if (!CypherSchema.Labels.Contains(label))
        {
            throw new ArgumentException($"Unknown label '{label}'. Allowed: {string.Join(", ", CypherSchema.Labels)}.", nameof(label));
        }

        var node = new CypherNode(id, label, properties.ToDictionary(p => p.Name, p => p.Value, StringComparer.Ordinal));
        _nodes[id] = node;
        return node;
    }

    public CypherNode AddPerson(PersonNode person) =>
        AddNode(person.Id.Value.ToString(System.Globalization.CultureInfo.InvariantCulture), "Person",
            ("name", person.PreferredName), ("sex", person.Sex.ToString()), ("isLiving", person.IsLiving));

    public CypherEdge AddEdge(string id, string fromId, string toId, string type,
        params (string Name, object? Value)[] properties)
    {
        if (!CypherSchema.EdgeTypes.Contains(type))
        {
            throw new ArgumentException($"Unknown edge type '{type}'. Allowed: {string.Join(", ", CypherSchema.EdgeTypes)}.", nameof(type));
        }

        var edge = new CypherEdge(id, fromId, toId, type,
            properties.ToDictionary(p => p.Name, p => p.Value, StringComparer.Ordinal));
        _edges.Add(edge);
        return edge;
    }

    /// <summary>Project a union Edge into the Cypher graph.</summary>
    public CypherEdge AddEdge(Edge edge)
    {
        if (edge.Value is null)
        {
            throw new InvalidOperationException("default(Edge) cannot be added; check Value for null first.");
        }

        static string N(NodeId id) => id.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        static string E(EdgeId id) => id.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);

        return edge switch
        {
            ParentOf p => AddEdge(E(p.Id), N(p.ParentId), N(p.ChildId), "PARENT_OF",
                ("kind", p.Kind.ToString()),
                ("isBiological", p.Kind.PassesDna()),
                ("isLegal", p.Kind.IsLegal())),
            Spouse s => AddEdge(E(s.Id), N(s.PersonAId), N(s.PersonBId), "SPOUSE"),
            Witness w => AddEdge(E(w.Id), N(w.PersonId), N(w.EventId), "WITNESS", ("role", w.Role.ToString())),
            SegmentPassesThrough seg => AddEdge(E(seg.Id),
                $"segment:{seg.Chromosome}:{seg.StartPosition}-{seg.EndPosition}", N(seg.PersonId),
                "SEGMENT_PASSES_THROUGH",
                ("chromosome", seg.Chromosome), ("startPosition", seg.StartPosition),
                ("endPosition", seg.EndPosition), ("centimorgans", seg.Centimorgans),
                ("sourceKitId", N(seg.SourceKitId))),
            MatchTo m => AddEdge(E(m.Id), N(m.PersonAId), N(m.PersonBId), "MATCH_TO",
                ("sharedCentimorgans", m.SharedCentimorgans), ("segmentCount", m.SegmentCount)),
        };
    }

    /// <summary>Project a genogram birth event + BORN_IN edges for its children.</summary>
    public CypherNode AddBirthEvent(Genogram.BirthEvent birth)
    {
        var id = birth.Id.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var node = AddNode(id, "BirthEvent",
            ("multiplicity", birth.MultiplicityLabel),
            ("childCount", (long)birth.ChildCount),
            ("zygosity", birth.Zygosity.ToString()),
            ("label", birth.Label));
        foreach (var child in birth.Children)
        {
            AddEdge($"born:{child.Value}->{id}",
                child.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                id, "BORN_IN",
                ("identicalGroup", birth.ZygoteGroups
                    .Select((g, i) => (g, i))
                    .Where(x => x.g.IsIdenticalSet && x.g.Children.Contains(child))
                    .Select(x => (object?)(long)x.i)
                    .FirstOrDefault()));
        }
        return node;
    }

    public CypherNode? Node(string id) => _nodes.TryGetValue(id, out var node) ? node : null;
}
