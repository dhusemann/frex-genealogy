using Genealogy.Graph;
using Genealogy.Graph.Nodes;

namespace Genealogy.Graph.Nodes;

public sealed record BirthEventNode
    : EventNode
{
    public MultipleBirthInfo? MultipleBirth { get; init; }
}
