namespace Genealogy.Gedcom.Models;

public sealed class GedcomParseResult
{
    public GedcomDocument? Document { get; set; }

    public List<GedcomIssue> Issues { get; } = [];

    public bool HasErrors =>
        Issues.Any(i =>
            i.Severity == GedcomSeverity.Error);
}
