namespace Genealogy.Gedcom.Models;

public sealed class GedcomNode
{
    public int Level { get; set; }

    public string? XrefId { get; set; }

    public string Tag { get; set; } = string.Empty;

    public string? Value { get; set; }

    public GedcomNode? Parent { get; set; }

    public List<GedcomNode> Children { get; } = [];
}
