using System.Text;
using System.Text.Json;
using Genealogy.Dna.Gedmatch;

namespace Genealogy.Dna.Frex;

/// <summary>FREX segment-observation exchange (spec v0.2 §8/§13):
/// observations only — kit GUIDs/numbers, cM, segment coordinates on a
/// named build, consent scope. FREX never carries full raw DNA data;
/// the validator rejects raw genotype payloads.</summary>
public static class FrexSegmentExchange
{
    public static string ExportJsonl(
        IEnumerable<SegmentObservation> segments,
        IEnumerable<GedmatchMatchRow>? matches = null)
    {
        var sb = new StringBuilder();
        sb.AppendLine(JsonSerializer.Serialize(new
        {
            frex = "0.2",
            profile = "dna-observations",
            rawDna = "never carried",
            exportedAt = DateTimeOffset.UtcNow,
        }));
        foreach (var s in segments)
        {
            if ((s.Consent & DnaConsentScope.NoRedistribution) != 0
                || (s.Consent & DnaConsentScope.SegmentExchange) == 0)
                continue; // scope does not allow exchange: withheld, not leaked
            sb.AppendLine(JsonSerializer.Serialize(new
            {
                type = "segmentObservation",
                id = s.Id,
                kitA = new { guid = s.KitAId, gedmatchKit = s.KitANumber },
                kitB = new { guid = s.KitBId, gedmatchKit = s.KitBNumber },
                chromosome = s.Chromosome,
                start = s.StartPosition,
                end = s.EndPosition,
                centimorgans = s.Centimorgans,
                snpCount = s.SnpCount,
                build = s.Build.ToString(),
                observedAt = s.ObservedAt,
                sourceKind = s.SourceKind.ToString(),
                sourceFileSha256 = s.SourceFileSha256,
                consent = s.Consent.ToString(),
                triangulationGroup = s.TriangulationGroupId,
            }));
        }
        foreach (var m in matches ?? [])
            sb.AppendLine(JsonSerializer.Serialize(new
            {
                type = "matchObservation",
                kit = new { guid = m.KitId, gedmatchKit = m.KitNumber },
                totalCentimorgans = m.TotalCentimorgans,
                largestSegmentCentimorgans = m.LargestSegmentCentimorgans,
                segmentCount = m.SegmentCount,
                observedAt = m.ObservedAt,
            }));
        return sb.ToString();
    }

    private static readonly string[] RawKeys =
        ["rsid", "allele", "allele1", "allele2", "genotype", "genotypes",
         "vcf", "bam", "rawdata", "snpArray", "calls"];

    /// <summary>Validate a FREX JSONL payload: every line JSON, segment
    /// records carry a named build, and NO raw genotype payload anywhere
    /// (key names or VCF/allele content). Returns issue list; empty = ok.</summary>
    public static IReadOnlyList<string> Validate(string jsonl)
    {
        var issues = new List<string>();
        var lineNo = 0;
        foreach (var line in jsonl.Split('\n',
                     StringSplitOptions.RemoveEmptyEntries))
        {
            lineNo++;
            JsonDocument doc;
            try { doc = JsonDocument.Parse(line); }
            catch (JsonException)
            {
                issues.Add($"Line {lineNo}: not valid JSON.");
                continue;
            }
            using (doc)
            {
                foreach (var key in AllKeys(doc.RootElement))
                    if (RawKeys.Contains(key, StringComparer.OrdinalIgnoreCase))
                        issues.Add(
                            $"Line {lineNo}: raw DNA payload key '{key}' rejected — "
                            + "FREX carries observations only, never raw data.");
                var lower = line.ToLowerInvariant();
                if (lower.Contains("##fileformat=vcf")
                    || lower.Contains("\"allele"))
                    issues.Add($"Line {lineNo}: raw genotype content rejected.");
                if (doc.RootElement.TryGetProperty("type", out var t)
                    && t.GetString() == "segmentObservation"
                    && (!doc.RootElement.TryGetProperty("build", out var b)
                        || b.GetString() is null or "Unknown"))
                    issues.Add(
                        $"Line {lineNo}: segment observation without a named "
                        + "coordinate build (GRCh37/GRCh38 required).");
            }
        }
        if (lineNo == 0) issues.Add("Empty FREX payload.");
        return issues;
    }

    private static IEnumerable<string> AllKeys(JsonElement el)
    {
        if (el.ValueKind == JsonValueKind.Object)
            foreach (var prop in el.EnumerateObject())
            {
                yield return prop.Name;
                foreach (var k in AllKeys(prop.Value)) yield return k;
            }
        else if (el.ValueKind == JsonValueKind.Array)
            foreach (var item in el.EnumerateArray())
                foreach (var k in AllKeys(item)) yield return k;
    }
}
