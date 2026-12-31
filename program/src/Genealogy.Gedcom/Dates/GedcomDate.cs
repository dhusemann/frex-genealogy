namespace Genealogy.Gedcom.Dates;

public sealed class GedcomDate
{
    public string OriginalText { get; set; } = "";

    public DateOnly? ExactDate { get; set; }

    public bool IsApproximate { get; set; }
}
