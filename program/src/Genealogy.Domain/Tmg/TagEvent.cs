// NEW DESIGN (project author, 2026-12-28): modernized TMG-style model.
// TMG (The Master Genealogist) is discontinued; this is style
// inspiration only, no copied assets/code.
namespace Genealogy.Domain.Tmg;

/// <summary>One TMG-style tag: birth, marriage, death, or custom.</summary>
public sealed class TagEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PrincipalPersonId { get; set; }
    public string TagType { get; set; } = "";        // BIRT, MARR, DEAT, custom label
    public bool IsPrimary { get; set; }
    public string? DateText { get; set; }             // as entered, e.g. "circa 1829"
    public string? SortDate { get; set; }             // ISO-ish sort key
    public string? Place { get; set; }
    public string? Memo { get; set; }
    public string? SentenceTemplateOverride { get; set; }
    public List<Witness> Witnesses { get; } = [];
    public List<TagCitation> Citations { get; } = [];
}

/// <summary>A witness/participant on a tag, with a role.</summary>
public sealed class Witness
{
    public Guid PersonId { get; set; }
    public string Role { get; set; } = "Witness";     // Witness, Informant, Minister, ...
    public string? Memo { get; set; }
}

/// <summary>Source citation attached to one tag (TMG per-tag citations).</summary>
public sealed class TagCitation
{
    public Guid SourceId { get; set; }
    public string? Detail { get; set; }               // page / entry / URL detail
    public string? Surety { get; set; }               // TMG-style surety, free text for now
    public string? Memo { get; set; }
}
