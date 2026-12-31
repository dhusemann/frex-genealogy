namespace Genealogy.Gedcom.Models;

public sealed class GedcomLine
{
    public int LineNumber { get; set; }

    public int Level { get; set; }

    public string? XrefId { get; set; }

    public string Tag { get; set; } = string.Empty;

    public string? Value { get; set; }

    public string Raw { get; set; } = string.Empty;
}
