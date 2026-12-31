using Genealogy.Graph.Nodes;

namespace Genealogy.Graph.Genogram;

/// <summary>How many children one birth event produced.</summary>
public enum BirthMultiplicity
{
    Single = 1,
    Twin = 2,
    Triplet = 3,
    Quadruplet = 4,
    Quintuplet = 5,
    Sextuplet = 6,
    Septuplet = 7,
    Octuplet = 8,
}

/// <summary>
/// Zygosity of a multiple birth, derived from its zygote groups:
/// all children from one zygote = Monozygotic (identical); every child
/// from its own zygote = Polyzygotic (fraternal for twins); a mix of
/// identical sets and singletons = Mixed (e.g. triplets 2 identical + 1).
/// </summary>
public enum Zygosity
{
    Unknown = 0,
    Single,
    Monozygotic,
    Polyzygotic,
    Mixed,
}

/// <summary>
/// Children who came from one zygote. Size 1 = fraternal singleton within
/// the birth; size 2+ = identical set. A birth event's groups must
/// partition its children exactly — that partition IS the zygosity claim,
/// so invalid combinations (a child in two groups, a missing child, an
/// "identical" group of one) are validation errors, not display choices.
/// </summary>
public sealed record ZygoteGroup(IReadOnlyList<NodeId> Children)
{
    public bool IsIdenticalSet => Children.Count > 1;
}

/// <summary>
/// HEADLINE FEATURE (project author, 2026-12-28): no other genealogy program
/// shows a genogram tree with the birth event itself — single vs
/// multiple, and zygosity. Here the birth event is a first-class node
/// grouping its siblings; the tree draws children hanging from the
/// birth event, identical sets joined by the genogram bar.
///
/// Model (FREX §8.4): one delivery, recorded once — the same record
/// from both sides. A child has exactly one birth event, carrying the
/// workbench birth conclusion (one date/place, assertions underneath);
/// the mother/parents have one birth event per delivery, single or
/// multiple children grouped in it. ParentIds lists biological
/// parents where known; either may be absent (unknown), never a
/// placeholder person.
/// </summary>
public sealed record BirthEvent(
    NodeId Id,
    IReadOnlyList<NodeId> Children,
    IReadOnlyList<ZygoteGroup> ZygoteGroups,
    DateValue? Date = null,
    NodeId? PlaceId = null,
    IReadOnlyList<NodeId>? ParentIds = null)
{
    public int ChildCount => Children.Count;

    public BirthMultiplicity? Multiplicity =>
        ChildCount is >= 1 and <= 8 ? (BirthMultiplicity)ChildCount : null;

    public string MultiplicityLabel => Multiplicity?.ToString() ?? $"{ChildCount}-tuple";

    public Zygosity Zygosity
    {
        get
        {
            if (ChildCount == 1)
            {
                return Zygosity.Single;
            }

            if (ZygoteGroups.Count == 0)
            {
                return Zygosity.Unknown;
            }

            if (ZygoteGroups.Count == 1)
            {
                return Zygosity.Monozygotic;
            }

            return ZygoteGroups.All(g => g.Children.Count == 1)
                ? Zygosity.Polyzygotic
                : Zygosity.Mixed;
        }
    }

    /// <summary>Human label, e.g. "Triplets — 2 identical + 1 fraternal".</summary>
    public string Label => Zygosity switch
    {
        Zygosity.Single => "Single birth",
        Zygosity.Monozygotic => $"{MultiplicityLabel}s — identical (monozygotic)",
        Zygosity.Polyzygotic => ChildCount == 2
            ? "Twins — fraternal (dizygotic)"
            : $"{MultiplicityLabel}s — fraternal (polyzygotic)",
        Zygosity.Mixed => $"{MultiplicityLabel}s — mixed: " + string.Join(" + ",
            ZygoteGroups.OrderByDescending(g => g.Children.Count)
                .Select(g => g.IsIdenticalSet ? $"{g.Children.Count} identical" : "1 fraternal")),
        _ => $"{MultiplicityLabel}s — zygosity unknown",
    };

    /// <summary>
    /// Valid-combination rules. Returns issues; empty = valid.
    /// Triplets can only be 3 identical, 2 identical + 1 fraternal, or
    /// 3 fraternal — the partition model makes every other claim
    /// unrepresentable, and these checks catch malformed partitions.
    /// </summary>
    public IReadOnlyList<string> Validate()
    {
        var issues = new List<string>();
        if (ChildCount == 0)
        {
            issues.Add("Birth event has no children.");
            return issues;
        }

        if (Children.Distinct().Count() != ChildCount)
        {
            issues.Add("Birth event lists a child more than once.");
        }

        var parents = ParentIds ?? [];
        if (parents.Distinct().Count() != parents.Count)
        {
            issues.Add("Birth event lists a parent more than once.");
        }

        if (parents.Intersect(Children).Any())
        {
            issues.Add("Birth event lists a parent as its own child.");
        }

        if (ChildCount > 1 && ZygoteGroups.Count == 0)
        {
            // Allowed: zygosity simply unknown. Not an error.
            return issues;
        }

        var grouped = ZygoteGroups.SelectMany(g => g.Children).ToList();
        if (grouped.Distinct().Count() != grouped.Count)
        {
            issues.Add("A child appears in more than one zygote group.");
        }

        if (!grouped.OrderBy(id => id.Value).SequenceEqual(Children.OrderBy(id => id.Value)))
        {
            issues.Add("Zygote groups must partition the children exactly (every child in exactly one group).");
        }

        if (ZygoteGroups.Any(g => g.Children.Count == 0))
        {
            issues.Add("Empty zygote group.");
        }

        return issues;
    }

    public bool IsValid => Validate().Count == 0;

    /// <summary>Convenience constructors for the common claims.</summary>
    public static BirthEvent Single(NodeId id, NodeId child, DateValue? date = null) =>
        new(id, [child], [new ZygoteGroup([child])], date);

    public static BirthEvent Identical(NodeId id, params NodeId[] children) =>
        new(id, children, [new ZygoteGroup(children)]);

    public static BirthEvent Fraternal(NodeId id, params NodeId[] children) =>
        new(id, children, children.Select(c => new ZygoteGroup([c])).ToList());

    public static BirthEvent UnknownZygosity(NodeId id, params NodeId[] children) =>
        new(id, children, []);
}
