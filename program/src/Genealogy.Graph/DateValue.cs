using Genealogy.Graph;
using Genealogy.Graph.Nodes;

namespace Genealogy.Graph.Nodes;

public sealed record DateValue
{
    public DateOnly? Start { get; init; }

    public DateOnly? End { get; init; }

    public DatePrecision Precision
        { get; init; }
}
