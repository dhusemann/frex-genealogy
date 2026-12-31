// GEDmatch segment importer (project author, 2026-12-30): legitimate export
// route ONLY. Files project author exports from GEDmatch for kits he controls.
// No scraping, no unofficial API, and NEVER raw genotype data: the model
// carries match/segment OBSERVATIONS only (kit numbers, cM, segment
// coordinates). Raw data stays with the kit owner / testing service;
// FREX export of these records is observations-only and the FREX
// validator rejects raw payloads (see Genealogy.Dna.Frex).
using System.Security.Cryptography;
using System.Text;

namespace Genealogy.Dna.Gedmatch;

/// <summary>Coordinate build named on every segment. GEDmatch reports
/// GRCh37 (hg19) coordinates; lift-over is a NEW observation, never a
/// silent rewrite of an imported segment.</summary>
public enum GenomeBuild { Unknown, GRCh37, GRCh38 }

/// <summary>Consent scope recorded per kit/observation. Exchange beyond
/// recorded scope is non-conformant; two researchers cannot consent away
/// a third person's kit scope.</summary>
[Flags]
public enum DnaConsentScope
{
    None = 0,
    PlacementWork = 1,
    SegmentExchange = 2,
    Publication = 4,
    Research = 8,
    NoRedistribution = 16,
}

/// <summary>Which GEDmatch export a record came from.</summary>
public enum GedmatchExportKind
{
    Unknown,
    OneToMany,
    OneToOneSegments,
    Triangulation,
    SegmentSearch,
}

/// <summary>Stable kit identity: a GEDmatch kit number (e.g. AB1234567)
/// always maps to the same GUID (SHA-256 derived, UUID-shaped). Kits are
/// keyed by GUID; display name never merges kits.</summary>
public static class GedmatchKitId
{
    public static Guid FromKitNumber(string kitNumber)
    {
        var norm = Normalize(kitNumber);
        var hash = SHA256.HashData(
            Encoding.UTF8.GetBytes("gedmatch-kit:" + norm));
        var bytes = hash[..16];
        bytes[7] = (byte)((bytes[7] & 0x0F) | 0x50); // version 5 shape (Guid byte order)
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80); // RFC variant
        return new Guid(bytes);
    }

    public static string Normalize(string kitNumber) =>
        kitNumber.Trim().ToUpperInvariant().Replace(" ", "");
}

/// <summary>One dated segment observation between two kits. Coordinates
/// are base pairs on the named build. No genotype/allele data exists in
/// this record by design.</summary>
public sealed record SegmentObservation(
    Guid Id,
    Guid KitAId,
    Guid KitBId,
    string KitANumber,
    string KitBNumber,
    string Chromosome,
    long StartPosition,
    long EndPosition,
    double Centimorgans,
    int? SnpCount,
    GenomeBuild Build = GenomeBuild.GRCh37,
    DateTimeOffset? ObservedAt = null,
    GedmatchExportKind SourceKind = GedmatchExportKind.OneToOneSegments,
    string? SourceFileName = null,
    string? SourceFileSha256 = null,
    DnaConsentScope Consent = DnaConsentScope.PlacementWork,
    string? TriangulationGroupId = null)
{
    /// <summary>Dedupe key: same pair (either direction), same region,
    /// same build = same observation re-exported.</summary>
    public string DedupeKey
    {
        get
        {
            var (lo, hi) = string.CompareOrdinal(KitANumber, KitBNumber) <= 0
                ? (KitANumber, KitBNumber) : (KitBNumber, KitANumber);
            return $"{lo}|{hi}|{Chromosome}|{StartPosition}|{EndPosition}|{Build}";
        }
    }

    public bool Overlaps(SegmentObservation other) =>
        Build == other.Build
        && string.Equals(Chromosome, other.Chromosome,
            StringComparison.OrdinalIgnoreCase)
        && StartPosition <= other.EndPosition
        && other.StartPosition <= EndPosition;

    public long OverlapBasePairs(SegmentObservation other) =>
        Overlaps(other)
            ? Math.Min(EndPosition, other.EndPosition)
              - Math.Max(StartPosition, other.StartPosition) + 1
            : 0;
}

/// <summary>One one-to-many match row (totals, no segment coordinates).</summary>
public sealed record GedmatchMatchRow(
    Guid KitId,
    string KitNumber,
    string? KitName,
    double TotalCentimorgans,
    double? LargestSegmentCentimorgans,
    int? SegmentCount,
    double? EstimatedGenerations,
    DateTimeOffset? ObservedAt = null);

/// <summary>Result of parsing one export file, before confirm.</summary>
public sealed record GedmatchImportPreview(
    string PreviewId,
    string FileName,
    string FileSha256,
    GedmatchExportKind Kind,
    string? HomeKitNumber,
    IReadOnlyList<GedmatchMatchRow> Matches,
    IReadOnlyList<SegmentObservation> Segments,
    int RowsRead,
    int RowsSkipped,
    IReadOnlyList<string> Warnings)
{
    public int KitCount => Matches.Select(m => m.KitNumber)
        .Concat(Segments.SelectMany(s => new[] { s.KitANumber, s.KitBNumber }))
        .Distinct(StringComparer.OrdinalIgnoreCase).Count();
    public double TotalSegmentCm => Segments.Sum(s => s.Centimorgans);
}
