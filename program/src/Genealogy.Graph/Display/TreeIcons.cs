using Genealogy.Graph.Edges;

namespace Genealogy.Graph.Display;

/// <summary>Line style for a tree connector, by relationship kind.</summary>
public enum TreeLineStyle
{
    Solid,
    Dashed,
    Dotted,
    DashDot,
}

/// <summary>
/// An icon/badge as data: a UI (web/desktop) renders Name/Glyph/Color with
/// its own icon font or SVG set. No Family Historian assets are copied;
/// glyphs are plain Unicode symbols chosen for this program.
/// </summary>
public sealed record IconBadge(string Name, string Glyph, string Color, string Tooltip);

/// <summary>How one relationship kind is drawn on tree/person views.</summary>
public sealed record RelationshipDisplay(
    RelationshipKind Kind,
    IconBadge Badge,
    TreeLineStyle LineStyle,
    string LineColor);

/// <summary>
/// Family Historian-inspired icon/legend system: different icons on the
/// tree per relationship kind (biological vs legal in particular), plus
/// person badges for DNA tested / reconstructed kit / flags.
/// </summary>
public static class TreeIcons
{
    public static RelationshipDisplay For(RelationshipKind kind) => kind switch
    {
        RelationshipKind.Biological => new(kind,
            new IconBadge("biological", "🧬", "#1a7f37", "Biological parent — DNA passes through this link"),
            TreeLineStyle.Solid, "#1a7f37"),
        RelationshipKind.Adoptive => new(kind,
            new IconBadge("adoptive", "⚖", "#8250df", "Adoptive parent — legal parenthood, no DNA inheritance"),
            TreeLineStyle.Dashed, "#8250df"),
        RelationshipKind.LegalGuardian => new(kind,
            new IconBadge("legal-guardian", "§", "#8250df", "Legal parent / guardian — legal view only, no DNA inheritance"),
            TreeLineStyle.Dashed, "#8250df"),
        RelationshipKind.Foster => new(kind,
            new IconBadge("foster", "⌂", "#bf8700", "Foster parent"),
            TreeLineStyle.Dotted, "#bf8700"),
        RelationshipKind.Step => new(kind,
            new IconBadge("step", "↗", "#57606a", "Step-parent"),
            TreeLineStyle.DashDot, "#57606a"),
        _ => new(RelationshipKind.Unknown,
            new IconBadge("unknown", "?", "#8b949e", "Relationship kind not classified yet"),
            TreeLineStyle.Dotted, "#8b949e"),
    };

    /// <summary>Legend entries in display order, for tree/person view legend panel.</summary>
    public static IReadOnlyList<RelationshipDisplay> Legend { get; } =
    [
        For(RelationshipKind.Biological),
        For(RelationshipKind.Adoptive),
        For(RelationshipKind.LegalGuardian),
        For(RelationshipKind.Foster),
        For(RelationshipKind.Step),
        For(RelationshipKind.Unknown),
    ];

    // Person badges (shown on the person box, stackable).
    public static IconBadge DnaTested { get; } =
        new("dna-tested", "🧬", "#0969da", "DNA tested (real kit)");

    public static IconBadge ReconstructedKit { get; } =
        new("reconstructed-kit", "◐", "#bf8700", "Reconstructed kit building from descendants — virtual, never tested");

    public static IconBadge BrickWall { get; } =
        new("brick-wall", "🧱", "#cf222e", "Brick wall — parents unknown/unproven");

    public static IconBadge Living { get; } =
        new("living", "●", "#1a7f37", "Living");

    /// <summary>Badge for a TMG-style person flag value, e.g. Flag("DNA-Tested","Y").</summary>
    public static IconBadge Flag(string flagName, string value) =>
        new($"flag:{flagName}", "⚑", "#57606a", $"{flagName} = {value}");
}
