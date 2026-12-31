// NEW DESIGN (project author, 2026-12-28): reconstructed ancestor kits.
// Every non-tested person gets a VIRTUAL kit that accumulates
// segment evidence passing through them from tested descendants
// (Lazarus-style). A reconstructed kit is NOT a tested kit and
// must never be presented as one; coverage is always partial.
namespace Genealogy.Dna.Reconstruction;

public enum KitKind
{
    Tested,
    ReconstructedVirtual
}

/// <summary>Virtual kit for a non-tested person, built from descendants.</summary>
public sealed class ReconstructedKit
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PersonId { get; set; }
    public KitKind Kind { get; } = KitKind.ReconstructedVirtual;

    /// <summary>Always shown in UI: reconstructed, not tested.</summary>
    public string DisplayLabel => "Reconstructed (virtual) — not a tested kit";

    public List<SegmentEvidence> Segments { get; } = [];

    /// <summary>
    /// Rough coverage estimate 0..1: summed unique segment cM
    /// (capped per chromosome region when positions known) over
    /// ~3,400 cM haploid-equivalent autosomal total x2 sides.
    /// Estimate only; see docs/reconstructed-kits.md.
    /// </summary>
    public double CoverageEstimate =>
        Math.Min(1.0, Segments.Sum(s => s.Centimorgans ?? 0) / 6800.0);

    public bool HasConflicts => Segments.Any(s => s.ConflictNote is not null);
}

/// <summary>One piece of segment evidence passing through a person.</summary>
public sealed class SegmentEvidence
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Tested kit the segment was observed in.</summary>
    public Guid SourceTestedKitId { get; set; }
    public string SourceService { get; set; } = "";   // Ancestry, 23andMe, FTDNA, ...

    public string? Chromosome { get; set; }
    public long? StartPosition { get; set; }          // bp, if known
    public long? EndPosition { get; set; }
    public double? Centimorgans { get; set; }
    public int? SnpCount { get; set; }

    /// <summary>
    /// Descent path the segment is assigned through, tested
    /// descendant up to (and including) this person, by person id.
    /// </summary>
    public List<Guid> PathPersonIds { get; } = [];

    /// <summary>0..1 confidence this segment passed through this person.</summary>
    public double Confidence { get; set; }

    /// <summary>Set when evidence conflicts (e.g. two incompatible assignments).</summary>
    public string? ConflictNote { get; set; }

    public string? Memo { get; set; }
}
