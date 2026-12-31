using Genealogy.Graph;
using Genealogy.Graph.Nodes;

namespace Genealogy.Graph.Nodes;

public sealed record MultipleBirthGroup
{
    public int GroupId { get; init; }

    public MultipleBirthKind Kind { get; init; }

    public IReadOnlyList<NodeId> Children
        { get; init; }
        = Array.Empty<NodeId>();
}
