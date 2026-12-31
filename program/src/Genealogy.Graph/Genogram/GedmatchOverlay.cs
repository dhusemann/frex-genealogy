using Genealogy.Dna.Gedmatch;
using Genealogy.Dna.Reconstruction;

namespace Genealogy.Graph.Genogram;

/// <summary>Feed the genogram DNA overlay from imported GEDmatch segment
/// observations: aggregate segments per displayed person pair (cM total,
/// segment count), kit badges in GEDmatch orange. Person↔kit mapping is
/// explicit (kit number → person id); unmapped kits are reported, never
/// guessed by name.</summary>
public static class GedmatchGenogramOverlay
{
    public sealed record Result(
        GenogramDnaLayer Layer, IReadOnlyList<string> UnmappedKitNumbers);

    public static Result Build(
        IEnumerable<SegmentObservation> segments,
        IReadOnlyDictionary<string, Guid> personByKitNumber,
        IReadOnlyDictionary<string, GenogramDnaStatus>? statusByPair = null)
    {
        var segs = segments.ToList();
        var unmapped = segs
            .SelectMany(s => new[] { s.KitANumber, s.KitBNumber })
            .Where(k => !personByKitNumber.ContainsKey(k))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(k => k, StringComparer.Ordinal).ToList();

        var badges = personByKitNumber
            .Where(kv => segs.Any(s =>
                s.KitANumber == kv.Key || s.KitBNumber == kv.Key))
            .Select(kv => new GenogramKitBadge(
                kv.Value, GedmatchKitId.FromKitNumber(kv.Key), "GEDmatch"))
            .ToList();

        var matches = segs
            .Where(s => personByKitNumber.ContainsKey(s.KitANumber)
                        && personByKitNumber.ContainsKey(s.KitBNumber))
            .GroupBy(s => string.CompareOrdinal(s.KitANumber, s.KitBNumber) <= 0
                ? (s.KitANumber, s.KitBNumber) : (s.KitBNumber, s.KitANumber))
            .Select(g =>
            {
                var status = statusByPair is not null
                    && statusByPair.TryGetValue(
                        $"{g.Key.Item1}|{g.Key.Item2}", out var st)
                    ? st : GenogramDnaStatus.Solid;
                var cluster = g.Select(s => s.TriangulationGroupId)
                    .FirstOrDefault(t => t is not null);
                return new GenogramMatchOverlay(
                    Guid.NewGuid(),
                    personByKitNumber[g.Key.Item1],
                    personByKitNumber[g.Key.Item2],
                    GedmatchKitId.FromKitNumber(g.Key.Item1),
                    GedmatchKitId.FromKitNumber(g.Key.Item2),
                    Math.Round(g.Sum(s => s.Centimorgans), 1),
                    g.Count(), status,
                    ClusterId: cluster);
            }).ToList();

        return new Result(new GenogramDnaLayer(badges, matches), unmapped);
    }
}

/// <summary>Reconstructed-kit credit from GEDmatch segments: only where
/// project author has APPROVED the placement (placed ≠ accepted). Each approved
/// path credits its segments to every connector person on the path,
/// marked reconstructed, with source kit/path/confidence.</summary>
public static class GedmatchReconstructionCredit
{
    public sealed record ApprovedPlacement(
        string KitANumber, string KitBNumber,
        IReadOnlyList<Guid> ConnectorPathPersonIds,
        double Confidence = 0.8);

    public static int Credit(
        IEnumerable<SegmentObservation> segments,
        IEnumerable<ApprovedPlacement> approvedPlacements,
        IDictionary<Guid, ReconstructedKit> reconstructedByPerson)
    {
        var segs = segments.ToList();
        var credited = 0;
        foreach (var placement in approvedPlacements)
        {
            var pair = segs.Where(s =>
                (s.KitANumber == placement.KitANumber
                 && s.KitBNumber == placement.KitBNumber)
                || (s.KitANumber == placement.KitBNumber
                    && s.KitBNumber == placement.KitANumber)).ToList();
            foreach (var personId in placement.ConnectorPathPersonIds)
            {
                if (!reconstructedByPerson.TryGetValue(personId, out var kit))
                {
                    kit = new ReconstructedKit { PersonId = personId };
                    reconstructedByPerson[personId] = kit;
                }
                foreach (var seg in pair)
                {
                    if (kit.Segments.Any(e =>
                            e.Chromosome == seg.Chromosome
                            && e.StartPosition == seg.StartPosition
                            && e.EndPosition == seg.EndPosition))
                        continue; // already credited, never double-count
                    var evidence = new SegmentEvidence
                    {
                        SourceTestedKitId = seg.KitAId,
                        SourceService = "GEDmatch",
                        Chromosome = seg.Chromosome,
                        StartPosition = seg.StartPosition,
                        EndPosition = seg.EndPosition,
                        Centimorgans = seg.Centimorgans,
                        SnpCount = seg.SnpCount,
                        Confidence = placement.Confidence,
                        Memo = $"GEDmatch {seg.KitANumber}×{seg.KitBNumber} "
                               + $"{seg.Build}, approved placement",
                    };
                    evidence.PathPersonIds.AddRange(
                        placement.ConnectorPathPersonIds);
                    kit.Segments.Add(evidence);
                    credited++;
                }
            }
        }
        return credited;
    }
}
