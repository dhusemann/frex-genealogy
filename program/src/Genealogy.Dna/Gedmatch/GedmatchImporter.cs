using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Genealogy.Dna.Gedmatch;

/// <summary>Tolerant parser for GEDmatch export files project author downloads
/// himself: one-to-many CSV, one-to-one segment comparison CSV/TSV,
/// triangulation segment export, segment search results. Column names
/// vary between GEDmatch tools/versions, so headers are matched by
/// alias, never by position. Raw genotype files are rejected outright.</summary>
public static class GedmatchImporter
{
    private static readonly string[] RawMarkers =
        ["rsid", "allele1", "allele2", "genotype", "#chromosome\tposition\tgenotype"];

    public static GedmatchImportPreview Preview(
        byte[] bytes, string fileName,
        string? homeKitNumber = null,
        GedmatchExportKind kindHint = GedmatchExportKind.Unknown,
        DnaConsentScope consent = DnaConsentScope.PlacementWork,
        DateTimeOffset? observedAt = null)
    {
        var text = Encoding.UTF8.GetString(bytes).TrimStart('﻿');
        var sha = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        RejectRaw(text, fileName);

        var lines = text.Split('\n')
            .Select(l => l.TrimEnd('\r'))
            .Where(l => l.Trim().Length > 0 && !l.TrimStart().StartsWith('#'))
            .ToList();
        if (lines.Count < 2)
            throw new InvalidDataException(
                "GEDmatch export has no data rows (header + at least one row expected).");

        var delim = DetectDelimiter(lines[0]);
        var headers = Split(lines[0], delim)
            .Select(NormalizeHeader).ToList();
        var kind = kindHint != GedmatchExportKind.Unknown
            ? kindHint : DetectKind(headers);
        if (kind == GedmatchExportKind.Unknown)
            throw new InvalidDataException(
                "Could not recognise GEDmatch export kind from headers: "
                + string.Join(", ", headers)
                + ". Expected one-to-many, one-to-one segments, triangulation, or segment search columns.");

        var warnings = new List<string>();
        var matches = new List<GedmatchMatchRow>();
        var segments = new List<SegmentObservation>();
        var skipped = 0;
        var home = homeKitNumber is { Length: > 0 }
            ? GedmatchKitId.Normalize(homeKitNumber) : null;

        for (var i = 1; i < lines.Count; i++)
        {
            var cells = Split(lines[i], delim);
            var row = new Dictionary<string, string>();
            for (var c = 0; c < headers.Count && c < cells.Count; c++)
                row[headers[c]] = cells[c].Trim();
            try
            {
                if (kind == GedmatchExportKind.OneToMany)
                {
                    var kit = KitNumber(row, "kit", "kitnumber", "matchkit",
                        "kit2", "otherkit");
                    if (kit is null) { skipped++; continue; }
                    matches.Add(new GedmatchMatchRow(
                        GedmatchKitId.FromKitNumber(kit), kit,
                        Get(row, "name", "kitname", "alias"),
                        Num(row, "totalcm", "sharedcm", "totalsharedcm", "cm")
                            ?? throw new FormatException("missing total cM"),
                        Num(row, "largestcm", "largestsegment", "largestsegmentcm"),
                        Int(row, "segments", "segmentcount", "numsegments", "segs"),
                        Num(row, "generations", "estgenerations",
                            "estimatedgenerations", "gen"),
                        observedAt));
                }
                else
                {
                    var chr = Get(row, "chr", "chromosome", "chrom");
                    var start = Long(row, "start", "startposition",
                        "startlocation", "b37start", "startbp");
                    var end = Long(row, "end", "endposition",
                        "endlocation", "b37end", "endbp");
                    var cm = Num(row, "cm", "centimorgans", "segmentcm",
                        "sharedcm", "lengthcm");
                    if (chr is null || start is null || end is null || cm is null)
                    { skipped++; continue; }
                    if (end < start) (start, end) = (end, start);

                    // Kit pair: explicit columns win; otherwise the home
                    // kit (argument) against the row's kit column.
                    var a = KitNumber(row, "kit1", "kit", "kitnumber",
                        "primarykit", "kitnumber1");
                    var b = KitNumber(row, "kit2", "matchkit", "otherkit",
                        "kitnumber2", "matchingkit");
                    if (a is null && home is not null) a = home;
                    if (b is null && home is not null && a != home) b = home;
                    if (a is null || b is null)
                    {
                        skipped++;
                        if (warnings.Count < 5)
                            warnings.Add(
                                $"Row {i + 1}: segment without both kit numbers skipped "
                                + "(pass the home kit number for one-to-one exports).");
                        continue;
                    }
                    segments.Add(new SegmentObservation(
                        Guid.NewGuid(),
                        GedmatchKitId.FromKitNumber(a),
                        GedmatchKitId.FromKitNumber(b), a, b,
                        NormalizeChromosome(chr), start.Value, end.Value,
                        cm.Value,
                        Int(row, "snps", "snp", "snpcount", "numsnp"),
                        GenomeBuild.GRCh37, observedAt, kind,
                        fileName, sha, consent,
                        Get(row, "group", "triangulationgroup", "tg", "groupid")));
                }
            }
            catch (FormatException ex)
            {
                skipped++;
                if (warnings.Count < 5)
                    warnings.Add($"Row {i + 1} skipped: {ex.Message}");
            }
        }

        var dupes = segments.GroupBy(s => s.DedupeKey)
            .Count(g => g.Count() > 1);
        if (dupes > 0)
            warnings.Add($"{dupes} duplicate segment(s) in file; confirm keeps one copy each.");
        if (kind != GedmatchExportKind.OneToMany && segments.Count == 0)
            warnings.Add("No segments parsed; check home kit number and column headers.");
        if (kind == GedmatchExportKind.OneToMany && matches.Count == 0)
            warnings.Add("No match rows parsed; check column headers.");

        return new GedmatchImportPreview(
            Guid.NewGuid().ToString("N"), fileName, sha, kind, home,
            matches, segments, lines.Count - 1, skipped, warnings);
    }

    private static void RejectRaw(string text, string fileName)
    {
        var head = text[..Math.Min(text.Length, 4096)].ToLowerInvariant();
        var name = fileName.ToLowerInvariant();
        if (name.EndsWith(".vcf") || name.EndsWith(".bam")
            || head.Contains("##fileformat=vcf")
            || RawMarkers.Any(m => head.Contains(m)))
            throw new InvalidDataException(
                "Raw genotype data refused: this importer takes GEDmatch "
                + "match/segment export observations only. Raw data stays "
                + "with the kit owner and testing service; it is never "
                + "stored in the program exchange or FREX.");
    }

    private static GedmatchExportKind DetectKind(List<string> h)
    {
        bool Has(params string[] names) => names.Any(h.Contains);
        var hasSegment = Has("chr", "chromosome", "chrom")
            && Has("start", "startposition", "startlocation", "b37start")
            && Has("end", "endposition", "endlocation", "b37end");
        if (hasSegment && Has("group", "triangulationgroup", "tg", "groupid"))
            return GedmatchExportKind.Triangulation;
        if (hasSegment && Has("kit1", "kitnumber1", "primarykit")
            && Has("kit2", "kitnumber2", "matchingkit", "matchkit"))
            return GedmatchExportKind.SegmentSearch;
        if (hasSegment) return GedmatchExportKind.OneToOneSegments;
        if (Has("totalcm", "sharedcm", "totalsharedcm")
            && Has("kit", "kitnumber", "matchkit"))
            return GedmatchExportKind.OneToMany;
        return GedmatchExportKind.Unknown;
    }

    private static char DetectDelimiter(string header) =>
        header.Count(c => c == '\t') > header.Count(c => c == ',')
            ? '\t' : ',';

    private static string NormalizeHeader(string h) =>
        new string(h.Trim().ToLowerInvariant()
            .Where(char.IsLetterOrDigit).ToArray());

    private static string NormalizeChromosome(string chr)
    {
        var c = chr.Trim().ToUpperInvariant().Replace("CHR", "");
        return c switch { "23" => "X", "24" => "Y", "25" => "XY", "26" => "MT", _ => c };
    }

    private static string? Get(Dictionary<string, string> row,
        params string[] names)
    {
        foreach (var n in names)
            if (row.TryGetValue(n, out var v) && v.Length > 0) return v;
        return null;
    }

    private static string? KitNumber(Dictionary<string, string> row,
        params string[] names) =>
        Get(row, names) is { } v ? GedmatchKitId.Normalize(v) : null;

    private static double? Num(Dictionary<string, string> row,
        params string[] names) =>
        Get(row, names) is { } v
        && double.TryParse(v.Replace(",", ""),
            NumberStyles.Float, CultureInfo.InvariantCulture, out var d)
            ? d : null;

    private static long? Long(Dictionary<string, string> row,
        params string[] names) =>
        Get(row, names) is { } v
        && long.TryParse(v.Replace(",", ""),
            NumberStyles.Integer, CultureInfo.InvariantCulture, out var d)
            ? d : null;

    private static int? Int(Dictionary<string, string> row,
        params string[] names) =>
        Long(row, names) is { } v ? (int)v : null;

    // CSV/TSV split with double-quote support for comma files.
    private static List<string> Split(string line, char delim)
    {
        var cells = new List<string>();
        var cell = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (quoted && ch == '"' && i + 1 < line.Length && line[i + 1] == '"')
            { cell.Append('"'); i++; }
            else if (ch == '"' && delim == ',') quoted = !quoted;
            else if (ch == delim && !quoted)
            { cells.Add(cell.ToString()); cell.Clear(); }
            else cell.Append(ch);
        }
        cells.Add(cell.ToString());
        return cells;
    }
}
