namespace Genealogy.Graph.Edges;

/// <summary>
/// Pedigree link kind on a parent/child edge (Family Historian-inspired:
/// a child can link to biological, adoptive, foster, step, and legal/
/// guardian parents at the same time; each link carries its own kind).
/// DNA inheritance follows <see cref="Biological"/> only. Legal view
/// follows the kinds that carry legal parenthood (see
/// <see cref="RelationshipKindRules.IsLegal"/>).
/// </summary>
public enum RelationshipKind
{
    /// <summary>Not yet classified. Excluded from DNA paths; shown grey.</summary>
    Unknown = 0,

    /// <summary>Blood parent. The only kind DNA passes through.</summary>
    Biological,

    /// <summary>Adoptive parent. Legal parenthood, no DNA inheritance.</summary>
    Adoptive,

    /// <summary>Foster parent. Care relationship, not legal parenthood by default.</summary>
    Foster,

    /// <summary>Step-parent via a later partnership.</summary>
    Step,

    /// <summary>Legal parent / guardian without adoption (court order, guardianship).</summary>
    LegalGuardian,
}

public static class RelationshipKindRules
{
    /// <summary>DNA segment inheritance / cM expectation uses biological links only.</summary>
    public static bool PassesDna(this RelationshipKind kind) =>
        kind == RelationshipKind.Biological;

    /// <summary>Kinds that count as legal parenthood in legal view.</summary>
    public static bool IsLegal(this RelationshipKind kind) =>
        kind is RelationshipKind.Biological
            or RelationshipKind.Adoptive
            or RelationshipKind.LegalGuardian;

    /// <summary>Parse GEDCOM-ish / import text ("birth", "adopted", "foster", "step", "legal", "guardian").</summary>
    public static RelationshipKind Parse(string? text) => text?.Trim().ToLowerInvariant() switch
    {
        "biological" or "birth" or "blood" or "natural" => RelationshipKind.Biological,
        "adoptive" or "adopted" or "adoption" => RelationshipKind.Adoptive,
        "foster" => RelationshipKind.Foster,
        "step" or "step-parent" or "stepparent" => RelationshipKind.Step,
        "legal" or "guardian" or "legalguardian" or "legal guardian" => RelationshipKind.LegalGuardian,
        _ => RelationshipKind.Unknown,
    };
}
