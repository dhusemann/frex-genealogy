// NEW DESIGN (project author, 2026-12-28): modernized TMG-style model.
namespace Genealogy.Domain.Tmg;

/// <summary>TMG-style flag on a person (e.g. Living, DNA-Tested, Brick-Wall).</summary>
public sealed class PersonFlag
{
    public Guid PersonId { get; set; }
    public string FlagName { get; set; } = "";
    public string Value { get; set; } = "";           // Y/N or custom value set
}

/// <summary>Name variant: birth, married, aka, spelling variant.</summary>
public sealed class NameVariant
{
    public Guid PersonId { get; set; }
    public string NameType { get; set; } = "Birth";   // Birth, Married, AKA, ...
    public string GivenName { get; set; } = "";
    public string Surname { get; set; } = "";
    public bool IsPrimary { get; set; }
    public string? Memo { get; set; }
}

/// <summary>Research log / to-do entry, optionally tied to a person/tag.</summary>
public sealed class ResearchLogEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? PersonId { get; set; }
    public Guid? TagEventId { get; set; }
    public string Kind { get; set; } = "ToDo";        // ToDo, Log, NegativeSearch
    public string Text { get; set; } = "";
    public string Status { get; set; } = "Open";      // Open, Done, Deferred
    public DateOnly? DueDate { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Sentence template for narrative report preview, per tag type.</summary>
public sealed class SentenceTemplate
{
    public string TagType { get; set; } = "";
    public string Template { get; set; } = "";        // e.g. "[P] was born <[D]> <[L]>"
}
