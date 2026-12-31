namespace Genealogy.Domain;

/// <summary>
/// Pedigree link kind for a parent/child relationship (Family
/// Historian-inspired). Mirrors Genealogy.Graph RelationshipKind;
/// DNA inheritance follows Biological only, legal view follows
/// Biological/Adoptive/LegalGuardian.
/// </summary>
public enum PedigreeLinkKind
{
    Unknown = 0,
    Biological,
    Adoptive,
    Foster,
    Step,
    LegalGuardian,
}

/// <summary>One child linked into a family, with how they link.</summary>
public sealed class ChildLink
{
    public string ChildRef { get; set; } = "";

    public PedigreeLinkKind Kind { get; set; } = PedigreeLinkKind.Unknown;

    /// <summary>GEDCOM PEDI value as imported ("birth", "adopted", "foster", ...), if any.</summary>
    public string? GedcomPedi { get; set; }
}
