using Genealogy.Graph;
using Genealogy.Graph.Nodes;

namespace Genealogy.Graph.Nodes;

public enum DatePrecision : byte
{
    Exact,

    About,

    Before,

    After,

    Between
}
