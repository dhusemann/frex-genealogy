using Genealogy.Dna.KitManagement;
using Genealogy.Dna.MultiKit;

namespace Genealogy.Graph.Cypher;

/// <summary>Project multi-kit person linking into the Cypher graph:
/// (Person)-[:TESTED_BY {service, isPrimary, linkBasis}]->(Kit) per tested
/// kit, GUID retained on the Kit node, kits never merged. The reconstructed
/// virtual kit projects separately as HAS_RECONSTRUCTED_KIT with
/// tested=false — it is never a TESTED_BY kit.</summary>
public static class MultiKitProjection
{
    /// <param name="graph">Target graph.</param>
    /// <param name="registry">Multi-kit registry.</param>
    /// <param name="personNodeId">Maps a registry person id to an existing
    /// graph Person node id (e.g. demo ids); default "person:{guid}".</param>
    /// <param name="kitManagement">Optional control/status lookup per kit.</param>
    public static CypherGraph AddMultiKit(this CypherGraph graph, MultiKitRegistry registry,
        Func<Guid, string>? personNodeId = null,
        Func<Guid, (string Control, string Status)?>? kitManagement = null)
    {
        personNodeId ??= id => $"person:{id:D}";
        foreach (var group in registry.People)
        {
            var personId = personNodeId(group.PersonId);
            if (graph.Node(personId) is null)
                graph.AddNode(personId, "Person",
                    ("name", group.DisplayName),
                    ("kitCount", (long)group.Kits.Count),
                    ("isMultiKit", group.IsMultiKit));
            foreach (var kit in group.Kits)
            {
                var kitNodeId = $"kit:{kit.KitId:D}";
                graph.AddNode(kitNodeId, "Kit",
                    ("ownerName", group.DisplayName),
                    ("kitName", kit.KitName),
                    ("guid", kit.KitId.ToString("D")),
                    ("service", kit.ServiceBadge),
                    ("tested", true),
                    ("reconstructed", false),
                    ("isPrimary", kit.IsPrimary),
                    ("control", kitManagement?.Invoke(kit.KitId)?.Control),
                    ("status", kitManagement?.Invoke(kit.KitId)?.Status),
                    ("personId", group.PersonId.ToString("D")));
                graph.AddEdge($"tested-by:{personId}->{kit.KitId:D}",
                    personId, kitNodeId, "TESTED_BY",
                    ("service", kit.ServiceBadge),
                    ("isPrimary", kit.IsPrimary),
                    ("linkBasis", kit.LinkBasis.ToString()));
            }
            if (group.ReconstructedKit is { } reconstructed)
            {
                var nodeId = $"kit:reconstructed:{reconstructed.Id:D}";
                graph.AddNode(nodeId, "Kit",
                    ("ownerName", group.DisplayName),
                    ("kitName", reconstructed.DisplayLabel),
                    ("guid", reconstructed.Id.ToString("D")),
                    ("service", "Reconstructed (virtual)"),
                    ("tested", false),
                    ("reconstructed", true),
                    ("isPrimary", false),
                    ("personId", group.PersonId.ToString("D")));
                graph.AddEdge($"has-reconstructed:{personId}->{reconstructed.Id:D}",
                    personId, nodeId, "HAS_RECONSTRUCTED_KIT",
                    ("tested", false), ("reconstructed", true));
            }
        }
        return graph;
    }
}

/// <summary>Project managers/support assignments: Manager nodes +
/// (Manager)-[:MANAGES {permission}]->(Kit). Manager != owner.</summary>
public static class KitManagerProjection
{
    public static CypherGraph AddKitManagers(this CypherGraph graph, KitManager kitManager)
    {
        foreach (var manager in kitManager.Managers)
        {
            var managerId = $"manager:{manager.ManagerId:D}";
            graph.AddNode(managerId, "Manager", ("name", manager.DisplayName));
            foreach (var kit in kitManager.KitsSupportedBy(manager.ManagerId))
            {
                var permission = kitManager.EffectivePermission(manager.ManagerId, kit.KitId);
                if (graph.Node($"kit:{kit.KitId:D}") is null)
                    graph.AddNode($"kit:{kit.KitId:D}", "Kit",
                        ("kitName", kit.KitName), ("service", kit.ServiceBadge),
                        ("tested", true), ("reconstructed", false),
                        ("guid", kit.KitId.ToString("D")));
                graph.AddEdge($"manages:{manager.ManagerId:D}->{kit.KitId:D}",
                    managerId, $"kit:{kit.KitId:D}", "MANAGES",
                    ("permission", permission?.ToString()),
                    ("ownerName", kit.OwnerName));
            }
        }
        return graph;
    }
}
