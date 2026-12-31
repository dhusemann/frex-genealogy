using Genealogy.Graph;
using Genealogy.Graph.Nodes;

namespace Genealogy.Graph.Edges;

public sealed record ParticipationEdge
{
    public EdgeId Id { get; init; }

    public NodeId PersonId { get; init; }

    public NodeId EventId { get; init; }

    public EventRole Role { get; init; }
}
