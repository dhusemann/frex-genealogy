using Genealogy.Domain;

namespace Genealogy.Dna;

public sealed class DnaProfile
{
    public Guid Id { get; set; }

    public Guid PersonId { get; set; }

    public string TestProvider { get; set; } = "";
}
