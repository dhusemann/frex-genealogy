namespace Genealogy.Dna.TreeBuilder;

/// <summary>Review state. Placed != accepted: a proposal the engine places
/// stays Placed (or PossibleOnly) until project author approves it; only Approve
/// makes it Accepted, only Reject makes it Rejected.</summary>
public enum ProposalState { Proposed, PossibleOnly, Placed, NeedsReview, Accepted, Rejected }

/// <summary>Confidence tier. PossibleOnly is a general tier rule, not a
/// person: single distant/low-cM evidence with no shared-match support.
/// (In the Working Tree prototype only one match sat in this tier.)</summary>
public enum ConfidenceTier { PossibleOnly, Plausible, Supported, Strong }

public enum ProposedNodeRole { HomeKit, MatchKit, Connector, MrcaPartner }

public enum ProposedEdgeKind { ParentChild, Spouse }

public sealed record EvidenceItem(string Kind, string Description, Guid? KitId = null, double? Centimorgans = null);

/// <summary>A proposed tree person. Connectors/MRCA partners are unnamed
/// hypotheses ("Unknown connector"), never invented identities.</summary>
public sealed record ProposedPerson(
    string NodeId,
    string Label,
    ProposedNodeRole Role,
    Guid? KitId = null,
    string? ClusterId = null);

public sealed record ProposedEdge(
    string EdgeId,
    string FromNodeId,
    string ToNodeId,
    ProposedEdgeKind Kind,
    string? PlacementId = null);

/// <summary>One match's proposed placement: candidate relationships, the
/// hypothetical MRCA couple + connector path, evidence and confidence.</summary>
public sealed class PlacementProposal
{
    public required string PlacementId { get; init; }
    public required Guid HomeKitId { get; init; }
    public required Guid MatchKitId { get; init; }
    public required string MatchKitName { get; init; }
    public required double SharedCentimorgans { get; init; }
    public required int SegmentCount { get; init; }
    public string? ClusterId { get; init; }
    public required IReadOnlyList<(RelationshipCandidate Candidate, double Fit)> Candidates { get; init; }
    public RelationshipCandidate? BestCandidate => Candidates.FirstOrDefault().Candidate;
    /// <summary>Node ids from match kit up through connectors to MRCA partner A.</summary>
    public required IReadOnlyList<string> MatchSidePathNodeIds { get; init; }
    /// <summary>Node ids from home kit up through connectors to MRCA partner A.</summary>
    public required IReadOnlyList<string> HomeSidePathNodeIds { get; init; }
    public string? MrcaCoupleNodeIdA { get; init; }
    public string? MrcaCoupleNodeIdB { get; init; }
    public required IReadOnlyList<EvidenceItem> Evidence { get; init; }
    /// <summary>0..1, documented formula in DnaTreeBuilder; not a probability of proof.</summary>
    public required double Confidence { get; init; }
    public required ConfidenceTier Tier { get; init; }
    public ProposalState State { get; internal set; }
    public string? ReviewerNote { get; internal set; }
    public List<string> History { get; } = [];
}

/// <summary>A shared-match cluster (connected component) and its
/// hypothetical MRCA couple, shared by placements in the cluster.</summary>
public sealed record DnaCluster(
    string ClusterId,
    IReadOnlyList<Guid> MemberKitIds,
    int InternalEdgeCount,
    bool ContainsHomeKit,
    string? MrcaCoupleNodeIdA,
    string? MrcaCoupleNodeIdB)
{
    /// <summary>Observed edges / possible edges among members, 0..1.</summary>
    public double Density => MemberKitIds.Count < 2 ? 0
        : InternalEdgeCount / (MemberKitIds.Count * (MemberKitIds.Count - 1) / 2.0);
}

public sealed record TreeBuildResult(
    Guid HomeKitId,
    IReadOnlyList<DnaCluster> Clusters,
    IReadOnlyList<PlacementProposal> Placements,
    IReadOnlyList<ProposedPerson> ProposedPeople,
    IReadOnlyList<ProposedEdge> ProposedEdges)
{
    public ProposedPerson? Person(string nodeId) => ProposedPeople.FirstOrDefault(p => p.NodeId == nodeId);
    public string LabelOf(string nodeId) => Person(nodeId)?.Label ?? nodeId;
}
