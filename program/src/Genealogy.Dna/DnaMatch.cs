using Genealogy.Domain;

namespace Genealogy.Dna;

public sealed class DnaMatch
{
    public Guid MatchId { get; set; }

    public Guid PersonAId { get; set; }

    public Guid PersonBId { get; set; }

    public double SharedCm { get; set; }
}
