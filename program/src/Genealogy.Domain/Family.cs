namespace Genealogy.Domain;

public sealed class Family
{
    public Guid Id { get; set; }

    public string XrefId { get; set; } = "";

    public string? HusbandRef { get; set; }

    public string? WifeRef { get; set; }

    public List<string> ChildRefs { get; } = [];

    /// <summary>Children with pedigree link kind (biological/adoptive/legal/...).</summary>
    public List<ChildLink> ChildLinks { get; } = [];

    public string? MarriageDate { get; set; }

    public string? DivorceDate { get; set; }
}
