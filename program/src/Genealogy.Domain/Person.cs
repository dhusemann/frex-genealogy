namespace Genealogy.Domain;

public sealed class Person
{
    public Guid Id { get; set; }

    public string XrefId { get; set; } = "";

    public string GivenName { get; set; } = "";

    public string Surname { get; set; } = "";

    public string? Sex { get; set; }

    public string? BirthDate { get; set; }

    public string? DeathDate { get; set; }

    public List<string> FamilyChildRefs { get; } = [];

    public List<string> FamilySpouseRefs { get; } = [];
}
