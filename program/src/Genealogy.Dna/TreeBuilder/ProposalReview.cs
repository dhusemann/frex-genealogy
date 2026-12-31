using Genealogy.Dna.Reconstruction;

namespace Genealogy.Dna.TreeBuilder;

/// <summary>Result of approving a placement: reconstructed-kit credits for
/// every unknown connector / MRCA partner on the approved path.</summary>
public sealed record ApprovalResult(
    PlacementProposal Placement,
    IReadOnlyList<ReconstructedKit> ReconstructedKits);

/// <summary>
/// the project author's review gate. Placed != accepted: only Approve accepts, only
/// Reject rejects. Approving credits reconstructed (virtual) kits along the
/// approved path — segment evidence passes through each connector/MRCA
/// partner. Reconstructed is never a tested kit.
/// </summary>
public sealed class ProposalReview(TreeBuildResult build)
{
    private readonly Dictionary<string, ReconstructedKit> _kitsByNode = new(StringComparer.Ordinal);
    public IReadOnlyCollection<ReconstructedKit> ReconstructedKits => _kitsByNode.Values;

    public ApprovalResult Approve(string placementId, string? note = null)
    {
        var p = Find(placementId);
        if (p.State == ProposalState.Accepted)
            return new ApprovalResult(p, KitsFor(p));
        p.State = ProposalState.Accepted;
        p.ReviewerNote = note;
        p.History.Add($"Approved by reviewer{(note is null ? "" : $": {note}")}. Placed -> Accepted.");

        // Credit each unknown person on both sides of the approved path.
        var pathNodes = p.MatchSidePathNodeIds.Concat(p.HomeSidePathNodeIds)
            .Distinct(StringComparer.Ordinal)
            .Select(build.Person)
            .Where(person => person is not null &&
                person.Role is ProposedNodeRole.Connector or ProposedNodeRole.MrcaPartner)
            .Select(person => person!)
            .ToList();
        var pathPersonIds = p.MatchSidePathNodeIds.Select(NodeGuid).ToList();
        foreach (var person in pathNodes)
        {
            var kit = GetOrCreateKit(person);
            if (kit.Segments.Any(s => s.SourceTestedKitId == p.MatchKitId &&
                    s.Memo == p.PlacementId))
                continue; // idempotent: one credit per placement per person
            var evidence = new SegmentEvidence
            {
                SourceTestedKitId = p.MatchKitId,
                SourceService = "TreeBuilder proposal",
                Centimorgans = p.SharedCentimorgans,
                Confidence = p.Confidence,
                Memo = p.PlacementId,
            };
            evidence.PathPersonIds.AddRange(pathPersonIds);
            kit.Segments.Add(evidence);
        }
        return new ApprovalResult(p, KitsFor(p));
    }

    public PlacementProposal Reject(string placementId, string? note = null)
    {
        var p = Find(placementId);
        p.State = ProposalState.Rejected;
        p.ReviewerNote = note;
        p.History.Add($"Rejected by reviewer{(note is null ? "" : $": {note}")}. No reconstructed credit.");
        return p;
    }

    public PlacementProposal MarkNeedsReview(string placementId, string? note = null)
    {
        var p = Find(placementId);
        if (p.State is not (ProposalState.Accepted or ProposalState.Rejected))
            p.State = ProposalState.NeedsReview;
        p.ReviewerNote = note;
        p.History.Add("Marked needs-review.");
        return p;
    }

    private PlacementProposal Find(string placementId) =>
        build.Placements.FirstOrDefault(p => p.PlacementId == placementId)
        ?? throw new ArgumentException($"Unknown placement '{placementId}'.", nameof(placementId));

    private IReadOnlyList<ReconstructedKit> KitsFor(PlacementProposal p) =>
        p.MatchSidePathNodeIds.Concat(p.HomeSidePathNodeIds)
            .Distinct(StringComparer.Ordinal)
            .Where(_kitsByNode.ContainsKey).Select(id => _kitsByNode[id]).ToList();

    private ReconstructedKit GetOrCreateKit(ProposedPerson person)
    {
        if (!_kitsByNode.TryGetValue(person.NodeId, out var kit))
        {
            kit = new ReconstructedKit { PersonId = NodeGuid(person.NodeId) };
            _kitsByNode[person.NodeId] = kit;
        }
        return kit;
    }

    /// <summary>Stable Guid for a proposed node (until it becomes a real person).</summary>
    public static Guid NodeGuid(string nodeId)
    {
        var hash = System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes("dna-tree-builder:" + nodeId));
        return new Guid(hash.AsSpan(0, 16));
    }
}
