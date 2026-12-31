namespace Genealogy.Gedcom.Models;

public sealed class GedcomDocument
{
    public List<GedcomNode> Roots { get; } = [];

    public Dictionary<string, GedcomNode> Records { get; }
        = new(StringComparer.OrdinalIgnoreCase);

    public GedcomNode? Header =>
        Roots.FirstOrDefault(r => r.Tag == "HEAD");

    public GedcomNode? Trailer =>
        Roots.FirstOrDefault(r => r.Tag == "TRLR");

    public IEnumerable<GedcomNode> Individuals =>
        Roots.Where(r => r.Tag == "INDI");

    public IEnumerable<GedcomNode> Families =>
        Roots.Where(r => r.Tag == "FAM");
}
