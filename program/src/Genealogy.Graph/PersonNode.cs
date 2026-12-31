using Genealogy.Graph;
using Genealogy.Graph.Nodes;

namespace Genealogy.Graph.Nodes;

public sealed record PersonNode
{
    public NodeId Id { get; init; }

    public string PreferredName { get; init; } = "";

    public Sex Sex { get; init; }

    public bool IsLiving { get; init; }
}
