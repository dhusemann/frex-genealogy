using Genealogy.Graph;
using Genealogy.Graph.Nodes;

namespace Genealogy.Graph.Nodes;

public abstract record EventNode
{
    public NodeId Id { get; init; }

    public DateValue? Date { get; init; }

    public NodeId? PlaceId { get; init; }
}
