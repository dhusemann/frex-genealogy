namespace Genealogy.Gedcom.Models;

public sealed class GedcomIssue
{
    public GedcomSeverity Severity { get; init; }

    public int LineNumber { get; init; }

    public string Message { get; init; } = string.Empty;
}
