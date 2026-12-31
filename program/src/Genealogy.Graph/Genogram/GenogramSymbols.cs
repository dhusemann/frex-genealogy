using Genealogy.Graph.Display;
using Genealogy.Graph.Nodes;

namespace Genealogy.Graph.Genogram;

/// <summary>How people are drawn. PersonCards is the default tree view
/// (normal person cards/icons/badges). GenogramShapes (square/circle/
/// diamond) is a quick-and-dirty OPTIONAL toggle only (project author,
/// 2026-12-28) — never the default.</summary>
public enum TreeDisplayMode
{
    PersonCards,
    GenogramShapes,
}

/// <summary>Genogram person shape by sex — optional view only.</summary>
public enum GenogramShape
{
    Square,   // male
    Circle,   // female
    Diamond,  // unknown / other
}

/// <summary>
/// How a child's connector line is drawn from the birth event.
/// Identical siblings' lines are joined by a horizontal bar;
/// fraternal siblings form a plain V with no bar; a single birth
/// is one vertical line. This is the genogram convention no other
/// tree view shows, because no other tree has the birth event node.
/// </summary>
public enum BirthConnectorStyle
{
    SingleVertical,
    FraternalV,
    IdenticalBar,
}

/// <summary>Layout hint for one child of a birth event, for the renderer.</summary>
public sealed record GenogramChildLayout(
    NodeId ChildId,
    GenogramShape Shape,
    BirthConnectorStyle Connector,
    int? IdenticalGroupIndex,
    IconBadge? Badge);

public static class GenogramSymbols
{
    public static GenogramShape ShapeFor(Sex sex) => sex switch
    {
        Sex.Male => GenogramShape.Square,
        Sex.Female => GenogramShape.Circle,
        _ => GenogramShape.Diamond,
    };

    public static IconBadge BadgeFor(BirthEvent birth) => birth.Zygosity switch
    {
        Zygosity.Single => new("single-birth", "•", "#57606a", "Single birth"),
        Zygosity.Monozygotic => new("identical", "⫿", "#0969da",
            $"{birth.Label}. Identical siblings share ~100% DNA."),
        Zygosity.Polyzygotic => new("fraternal", "⋁", "#1a7f37",
            $"{birth.Label}. Fraternal siblings share ~50% DNA, like ordinary siblings."),
        Zygosity.Mixed => new("mixed-zygosity", "⫿⋁", "#8250df", birth.Label),
        _ => new("multiple-birth-zygosity-unknown", "⫿?", "#bf8700",
            $"{birth.Label} — multiple birth, zygosity unknown. " +
            "Record identical/fraternal when known — it changes DNA expectations."),
    };

    /// <summary>
    /// Per-child drawing instructions. Multiple birth is ALWAYS called
    /// out with a badge/grouping, even when zygosity is Unknown —
    /// unknown is a first-class state, not a missing badge.
    /// Shape is only used when mode is GenogramShapes; PersonCards
    /// (default) ignores it and draws normal person cards.
    /// </summary>
    public static IReadOnlyList<GenogramChildLayout> Layout(
        BirthEvent birth, Func<NodeId, Sex> sexOf,
        TreeDisplayMode mode = TreeDisplayMode.PersonCards)
    {
        var badge = birth.ChildCount > 1 ? BadgeFor(birth) : null;
        return birth.Children.Select(child =>
        {
            var groupIndex = birth.ZygoteGroups
                .Select((g, i) => (g, i))
                .Where(x => x.g.IsIdenticalSet && x.g.Children.Contains(child))
                .Select(x => (int?)x.i)
                .FirstOrDefault();
            var connector = birth.ChildCount == 1
                ? BirthConnectorStyle.SingleVertical
                : groupIndex is not null
                    ? BirthConnectorStyle.IdenticalBar
                    : BirthConnectorStyle.FraternalV;
            return new GenogramChildLayout(
                child, ShapeFor(sexOf(child)), connector, groupIndex, badge);
        }).ToList();
    }
}

/// <summary>
/// DNA implications of zygosity. Identical (monozygotic) siblings share
/// ~100% of autosomal DNA (~3,400+ cM, parent-child range and above):
/// a near-total match may be an identical twin, NOT a duplicate kit,
/// and one twin's tested kit effectively reconstructs the other's.
/// Fraternal siblings are ordinary full siblings (~50%, ~2,600 cM avg).
/// </summary>
public static class ZygosityDna
{
    /// <summary>Expected autosomal sharing percent between two children of this birth.</summary>
    public static double? ExpectedSharedPercent(BirthEvent birth, NodeId a, NodeId b)
    {
        if (a == b)
        {
            return 100.0;
        }

        if (!birth.Children.Contains(a) || !birth.Children.Contains(b))
        {
            return null; // not siblings of this birth event
        }

        if (birth.Zygosity == Zygosity.Unknown)
        {
            return null; // cannot predict until zygosity recorded
        }

        var sameZygote = birth.ZygoteGroups.Any(
            g => g.IsIdenticalSet && g.Children.Contains(a) && g.Children.Contains(b));
        return sameZygote ? 100.0 : 50.0;
    }

    public static bool AreIdentical(BirthEvent birth, NodeId a, NodeId b) =>
        a != b && birth.ZygoteGroups.Any(
            g => g.IsIdenticalSet && g.Children.Contains(a) && g.Children.Contains(b));

    /// <summary>
    /// Warning to show before merging kits or calling a ~100% match a
    /// duplicate: identical twins test as near-identical kits.
    /// </summary>
    public static string? DuplicateKitWarning(BirthEvent birth, NodeId a, NodeId b) =>
        AreIdentical(birth, a, b)
            ? "Identical (monozygotic) siblings: near-100% DNA sharing is expected. " +
              "Do not merge as duplicate kits; each twin keeps their own kit/person, " +
              "and segment evidence transfers between their reconstructed kits at full weight."
            : null;

    /// <summary>
    /// How much of a sibling's reconstructed kit a tested child's segments
    /// can fill: identical 1.0, fraternal ~0.5 expected, unknown = do not
    /// transfer until zygosity is recorded.
    /// </summary>
    public static double? ReconstructedTransferWeight(BirthEvent birth, NodeId from, NodeId to) =>
        ExpectedSharedPercent(birth, from, to) / 100.0;
}
