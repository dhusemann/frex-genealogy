using Genealogy.Dna.TreeBuilder;

namespace Genealogy.Graph.Cypher;

/// <summary>Project a blind DNA-to-tree build into the Cypher graph:
/// Proposal + Cluster nodes, PROPOSED_* edges (hypothetical, never proven),
/// IN_CLUSTER and PLACEMENT_FOR. Person nodes carry role/cluster props.</summary>
public static class TreeBuilderProjection
{
    public static CypherGraph AddTreeBuild(this CypherGraph graph, TreeBuildResult build,
        DnaObservationSet observations)
    {
        foreach (var cluster in build.Clusters)
        {
            graph.AddNode(cluster.ClusterId, "Cluster",
                ("memberCount", (long)cluster.MemberKitIds.Count),
                ("density", cluster.Density),
                ("containsHomeKit", cluster.ContainsHomeKit));
            foreach (var kitId in cluster.MemberKitIds)
            {
                graph.AddNode($"kit:{kitId:D}", "Kit",
                    ("ownerName", observations.NameOf(kitId)),
                    ("tested", true), ("reconstructed", false));
                graph.AddEdge($"in:{kitId:D}->{cluster.ClusterId}",
                    $"kit:{kitId:D}", cluster.ClusterId, "IN_CLUSTER");
            }
        }

        foreach (var person in build.ProposedPeople)
        {
            // Kit nodes already added above keep their Kit label; proposed
            // people (connectors/MRCA/home/match) project as Person.
            if (person.Role is ProposedNodeRole.Connector or ProposedNodeRole.MrcaPartner
                || graph.Node(person.NodeId) is null)
            {
                graph.AddNode(person.NodeId, "Person",
                    ("name", person.Label),
                    ("role", person.Role.ToString()),
                    ("clusterId", person.ClusterId),
                    ("proposed", true));
            }
        }

        foreach (var edge in build.ProposedEdges)
        {
            graph.AddEdge(edge.EdgeId, edge.FromNodeId, edge.ToNodeId,
                edge.Kind == ProposedEdgeKind.Spouse ? "PROPOSED_SPOUSE" : "PROPOSED_PARENT_OF",
                ("proposed", true));
        }

        foreach (var p in build.Placements)
        {
            graph.AddNode(p.PlacementId, "Proposal",
                ("matchKitName", p.MatchKitName),
                ("sharedCentimorgans", p.SharedCentimorgans),
                ("segmentCount", (long)p.SegmentCount),
                ("confidence", p.Confidence),
                ("tier", p.Tier.ToString()),
                ("state", p.State.ToString()),
                ("bestRelationship", p.BestCandidate?.Name),
                ("clusterId", p.ClusterId));
            graph.AddEdge($"placement-for:{p.PlacementId}", p.PlacementId,
                $"kit:{p.MatchKitId:D}", "PLACEMENT_FOR");
        }
        return graph;
    }
}
