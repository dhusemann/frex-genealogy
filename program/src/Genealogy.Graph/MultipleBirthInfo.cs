using Genealogy.Graph;
using Genealogy.Graph.Nodes;

namespace Genealogy.Graph.Nodes;

public sealed record MultipleBirthInfo
{
    /// <summary>
    /// Number of children produced
    /// by this birth event.
    /// </summary>
    public int ChildCount { get; init; }

    public IReadOnlyList<MultipleBirthGroup>
        Groups { get; init; }
        = Array.Empty<MultipleBirthGroup>();
}
