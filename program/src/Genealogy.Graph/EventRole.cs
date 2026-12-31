using Genealogy.Graph;
using Genealogy.Graph.Nodes;

namespace Genealogy.Graph.Edges;

public enum EventRole : byte
{
    Child,

    Father,

    Mother,

    Parent,

    Witness,

    Informant,

    Spouse
}
