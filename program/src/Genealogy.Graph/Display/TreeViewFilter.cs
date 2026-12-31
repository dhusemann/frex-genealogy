using Genealogy.Graph.Edges;

namespace Genealogy.Graph.Display;

/// <summary>Which parent links a tree/person view shows.</summary>
public enum TreeViewMode
{
    /// <summary>Every link, each with its own icon/line style.</summary>
    All,

    /// <summary>Biological links only — the DNA/pedigree view.</summary>
    Biological,

    /// <summary>Legal parenthood only (biological + adoptive + legal/guardian).</summary>
    Legal,
}

/// <summary>
/// Show/hide filter by relationship kind for tree rendering. A UI binds
/// checkboxes to <see cref="Visible"/>; presets cover the common views.
/// </summary>
public sealed record TreeViewFilter(IReadOnlySet<RelationshipKind> Visible)
{
    public static TreeViewFilter All { get; } = new(
        new HashSet<RelationshipKind>(Enum.GetValues<RelationshipKind>()));

    public static TreeViewFilter BiologicalOnly { get; } = new(
        new HashSet<RelationshipKind> { RelationshipKind.Biological });

    public static TreeViewFilter LegalOnly { get; } = new(
        new HashSet<RelationshipKind>
        {
            RelationshipKind.Biological,
            RelationshipKind.Adoptive,
            RelationshipKind.LegalGuardian,
        });

    public static TreeViewFilter For(TreeViewMode mode) => mode switch
    {
        TreeViewMode.Biological => BiologicalOnly,
        TreeViewMode.Legal => LegalOnly,
        _ => All,
    };

    public bool Shows(RelationshipKind kind) => Visible.Contains(kind);

    public bool Shows(ParentOf edge) => Shows(edge.Kind);

    public IEnumerable<ParentOf> Apply(IEnumerable<ParentOf> edges) =>
        edges.Where(Shows);
}

/// <summary>
/// Ancestor/descendant traversal that respects relationship kind.
/// DNA work (segment pass-through, reconstructed kits, cM expectation)
/// must use <see cref="BiologicalAncestors"/> — adoptive/legal/foster/step
/// links never carry DNA. Legal view uses <see cref="LegalAncestors"/>.
/// </summary>
public static class PedigreeTraversal
{
    public static IReadOnlySet<NodeId> BiologicalAncestors(
        NodeId person, IEnumerable<ParentOf> parentEdges, int maxGenerations = 50) =>
        Ancestors(person, parentEdges, k => k.PassesDna(), maxGenerations);

    public static IReadOnlySet<NodeId> LegalAncestors(
        NodeId person, IEnumerable<ParentOf> parentEdges, int maxGenerations = 50) =>
        Ancestors(person, parentEdges, k => k.IsLegal(), maxGenerations);

    public static IReadOnlySet<NodeId> Ancestors(
        NodeId person,
        IEnumerable<ParentOf> parentEdges,
        Func<RelationshipKind, bool> includeKind,
        int maxGenerations = 50)
    {
        var parentsOf = parentEdges
            .Where(e => includeKind(e.Kind))
            .GroupBy(e => e.ChildId)
            .ToDictionary(g => g.Key, g => g.Select(e => e.ParentId).ToList());

        var found = new HashSet<NodeId>();
        var frontier = new List<NodeId> { person };
        for (var generation = 0; generation < maxGenerations && frontier.Count > 0; generation++)
        {
            var next = new List<NodeId>();
            foreach (var child in frontier)
            {
                if (!parentsOf.TryGetValue(child, out var parents))
                {
                    continue;
                }

                foreach (var parent in parents)
                {
                    if (found.Add(parent))
                    {
                        next.Add(parent);
                    }
                }
            }

            frontier = next;
        }

        return found;
    }

    /// <summary>
    /// True when every parent link on some path child -> ancestor is
    /// biological, i.e. DNA could have passed through that path.
    /// </summary>
    public static bool DnaPathExists(NodeId child, NodeId ancestor, IEnumerable<ParentOf> parentEdges) =>
        BiologicalAncestors(child, parentEdges).Contains(ancestor);
}
