namespace Genealogy.Dna.Gedmatch;

public sealed record GedmatchConfirmResult(
    int MatchesAdded, int SegmentsAdded, int SegmentsDuplicate,
    int TriangulationGroups, IReadOnlyList<string> Notes);

/// <summary>Confirmed segment/match observations. Preview-then-confirm:
/// nothing enters the store from a preview until confirm, once.
/// Triangulation groups are computed from overlap: segments from 3+
/// kits overlapping one region (same build) form a group; imported
/// group ids are kept as recorded.</summary>
public sealed class GedmatchSegmentStore
{
    private readonly Dictionary<string, GedmatchImportPreview> _previews = [];
    private readonly Dictionary<string, SegmentObservation> _segments = [];
    private readonly List<GedmatchMatchRow> _matches = [];

    public IReadOnlyList<SegmentObservation> Segments =>
        _segments.Values.OrderBy(s => ChromosomeOrder(s.Chromosome))
            .ThenBy(s => s.StartPosition).ToList();
    public IReadOnlyList<GedmatchMatchRow> Matches => _matches;

    public void Stage(GedmatchImportPreview preview) =>
        _previews[preview.PreviewId] = preview;

    public bool Cancel(string previewId) => _previews.Remove(previewId);

    public GedmatchConfirmResult Confirm(string previewId)
    {
        if (!_previews.Remove(previewId, out var preview))
            throw new ArgumentException(
                "Unknown or already-used GEDmatch import preview.");
        var added = 0; var dupes = 0;
        foreach (var seg in preview.Segments)
        {
            if (_segments.TryAdd(seg.DedupeKey, seg)) added++;
            else dupes++;
        }
        _matches.AddRange(preview.Matches);
        var groups = ComputeTriangulationGroups();
        return new GedmatchConfirmResult(
            preview.Matches.Count, added, dupes, groups,
            [$"Source {preview.FileName} sha256 {preview.FileSha256[..12]}… "
             + $"({preview.Kind}); observations only, no raw data stored."]);
    }

    /// <summary>Assign triangulation group ids where 3+ distinct kits
    /// share an overlapping region. Returns group count. Segments with
    /// an imported group id keep it.</summary>
    public int ComputeTriangulationGroups()
    {
        var segs = _segments.Values.ToList();
        var assigned = new Dictionary<string, string>();
        var groupNo = 0;
        foreach (var chr in segs.GroupBy(s => (s.Chromosome, s.Build)))
        {
            var ordered = chr.OrderBy(s => s.StartPosition).ToList();
            var cluster = new List<SegmentObservation>();
            long clusterEnd = -1;
            void Flush()
            {
                var kits = cluster
                    .SelectMany(s => new[] { s.KitANumber, s.KitBNumber })
                    .Distinct(StringComparer.OrdinalIgnoreCase).Count();
                if (cluster.Count >= 3 && kits >= 3)
                {
                    groupNo++;
                    foreach (var s in cluster)
                        if (s.TriangulationGroupId is null)
                            assigned[s.DedupeKey] = $"TG-{groupNo}";
                }
                cluster.Clear(); clusterEnd = -1;
            }
            foreach (var seg in ordered)
            {
                if (cluster.Count > 0 && seg.StartPosition > clusterEnd)
                    Flush();
                cluster.Add(seg);
                clusterEnd = Math.Max(clusterEnd, seg.EndPosition);
            }
            Flush();
        }
        foreach (var (key, group) in assigned)
            _segments[key] = _segments[key] with { TriangulationGroupId = group };
        return _segments.Values
            .Select(s => s.TriangulationGroupId)
            .Where(g => g is not null).Distinct().Count();
    }

    public IReadOnlyList<SegmentObservation> SegmentsForPair(
        string kitA, string kitB)
    {
        var a = GedmatchKitId.Normalize(kitA);
        var b = GedmatchKitId.Normalize(kitB);
        return Segments.Where(s =>
            (s.KitANumber == a && s.KitBNumber == b)
            || (s.KitANumber == b && s.KitBNumber == a)).ToList();
    }

    public IReadOnlyList<string> KitNumbers => Segments
        .SelectMany(s => new[] { s.KitANumber, s.KitBNumber })
        .Concat(_matches.Select(m => m.KitNumber))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(k => k, StringComparer.Ordinal).ToList();

    internal static int ChromosomeOrder(string chr) => chr switch
    {
        "X" => 23, "Y" => 24, "XY" => 25, "MT" => 26,
        _ => int.TryParse(chr, out var n) ? n : 99,
    };
}

/// <summary>Chromosome browser data: GRCh37 chromosome lengths and
/// segment bars scaled 0..1 per chromosome, triangulation groups
/// coloured deterministically.</summary>
public static class ChromosomeBrowser
{
    // GRCh37 (hg19) lengths, bp.
    public static readonly IReadOnlyDictionary<string, long> LengthsGRCh37 =
        new Dictionary<string, long>
        {
            ["1"] = 249250621, ["2"] = 243199373, ["3"] = 198022430,
            ["4"] = 191154276, ["5"] = 180915260, ["6"] = 171115067,
            ["7"] = 159138663, ["8"] = 146364022, ["9"] = 141213431,
            ["10"] = 135534747, ["11"] = 135006516, ["12"] = 133851895,
            ["13"] = 115169878, ["14"] = 107349540, ["15"] = 102531392,
            ["16"] = 90354753, ["17"] = 81195210, ["18"] = 78077248,
            ["19"] = 59128983, ["20"] = 63025520, ["21"] = 48129895,
            ["22"] = 51304566, ["X"] = 155270560, ["Y"] = 59373566,
            ["MT"] = 16571,
        };

    public sealed record Bar(
        string Chromosome, double StartFraction, double EndFraction,
        double Centimorgans, int? SnpCount, string KitA, string KitB,
        string? TriangulationGroupId, string Color, long Start, long End);

    public sealed record ChromosomeRow(
        string Chromosome, long Length, IReadOnlyList<Bar> Bars);

    public static IReadOnlyList<ChromosomeRow> Build(
        IEnumerable<SegmentObservation> segments)
    {
        var byChr = segments.GroupBy(s => s.Chromosome)
            .ToDictionary(g => g.Key, g => g.ToList(),
                StringComparer.OrdinalIgnoreCase);
        return LengthsGRCh37.Keys
            .OrderBy(GedmatchSegmentStore.ChromosomeOrder)
            .Select(chr =>
            {
                var len = LengthsGRCh37[chr];
                var bars = byChr.TryGetValue(chr, out var segs)
                    ? segs.OrderBy(s => s.StartPosition).Select(s => new Bar(
                        chr,
                        Math.Clamp((double)s.StartPosition / len, 0, 1),
                        Math.Clamp((double)s.EndPosition / len, 0, 1),
                        s.Centimorgans, s.SnpCount,
                        s.KitANumber, s.KitBNumber,
                        s.TriangulationGroupId,
                        GroupColor(s.TriangulationGroupId),
                        s.StartPosition, s.EndPosition)).ToList()
                    : [];
                return new ChromosomeRow(chr, len, bars);
            }).ToList();
    }

    public static string GroupColor(string? groupId)
    {
        if (groupId is null) return "#d97706"; // GEDmatch orange, ungrouped
        string[] palette =
            ["#7c3aed", "#0e7c86", "#b45309", "#be185d", "#1d4ed8",
             "#15803d", "#a16207", "#0f766e"];
        var hash = 0;
        foreach (var ch in groupId) hash = hash * 31 + ch;
        return palette[Math.Abs(hash) % palette.Length];
    }
}
