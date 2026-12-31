// Importers/interpreters for already-worked data (project author, 2026-12-28:
// "when we look at data from what we have already worked on, program
// should be able to interpret it").
//
// Formats: Ancestry match CSV, ThruLines CSV, GEDCOM worked data
// (DNA Markers GUID facts, match notes, picture filenames), match-note
// text, tags/picture status, Python inbox CSVs. SQLite is in
// PythonSqliteImporter.cs.
//
// Rules: provenance on every record (source format/file/row), unknown
// fields kept raw, nothing invented — unparseable GUIDs/cMs stay raw
// with a warning, ThruLines paths stay hypothetical proposals.
using System.Globalization;
using System.Text.RegularExpressions;
using Genealogy.Dna.KitManagement;
using Genealogy.Dna.TreeBuilder;
using Genealogy.Gedcom.Models;
using Genealogy.Gedcom.Parsing;

namespace Genealogy.Graph.Importers;

public sealed record ImportProvenance(
    string SourceFormat,
    string SourceName,
    int? RowNumber = null,
    DateTimeOffset? ImportedUtc = null);

public sealed record ImportedRecord<T>(
    T Value,
    ImportProvenance Provenance,
    IReadOnlyDictionary<string, string> RawFields,
    IReadOnlyList<string> UnknownFields,
    IReadOnlyList<string> Warnings);

public sealed record ImportResult<T>(
    IReadOnlyList<ImportedRecord<T>> Records,
    IReadOnlyList<string> Warnings,
    DnaObservationSet? Observations = null);

/// <summary>Parsed match note: cM/segments/MRCA/path/GUID when stated.
/// Anything not stated stays null — never invented.</summary>
public sealed record ParsedMatchNote(
    string RawNote,
    double? SharedCentimorgans,
    int? SegmentCount,
    double? LongestSegmentCentimorgans,
    Guid? KitGuid,
    string? KitOwnerName,
    string? MrcaCouple,
    IReadOnlyList<string> PathNames,
    string? RelationshipText,
    bool NeedsInvestigation);

public static partial class MatchNoteParser
{
    [GeneratedRegex(@"(?<cm>\d+(?:\.\d+)?)\s*cM\s*(?:/|,)?\s*(?<seg>\d+)\s*(?:seg|segments)?", RegexOptions.IgnoreCase)]
    private static partial Regex CmSegments();
    [GeneratedRegex(@"(?<cm>\d+(?:\.\d+)?)\s*cM\b", RegexOptions.IgnoreCase)]
    private static partial Regex CmOnly();
    [GeneratedRegex(@"\b[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}\b")]
    private static partial Regex GuidPattern();
    [GeneratedRegex(@"MRCA[:\s]+(?<mrca>[^\n;.]+)", RegexOptions.IgnoreCase)]
    private static partial Regex MrcaPattern();
    [GeneratedRegex(@"longest(?:\s+segment)?\s*(?<cm>\d+(?:\.\d+)?)\s*cM", RegexOptions.IgnoreCase)]
    private static partial Regex LongestPattern();
    [GeneratedRegex(@"\b(?<rel>(?:half\s+)?(?:\d+(?:st|nd|rd|th)\s+cousin(?:\s+\d+x\s+removed)?|grand-?(?:uncle|aunt)|great-grand-?(?:uncle|aunt)|parent|child|sibling|half-sibling))\b", RegexOptions.IgnoreCase)]
    private static partial Regex RelationshipPattern();

    public static ParsedMatchNote Parse(string note)
    {
        ArgumentNullException.ThrowIfNull(note);
        double? cm = null; int? segments = null;
        var m = CmSegments().Match(note);
        if (m.Success && int.TryParse(m.Groups["seg"].Value, out var seg) && seg is > 0 and < 200)
        {
            cm = double.Parse(m.Groups["cm"].Value, CultureInfo.InvariantCulture);
            segments = seg;
        }
        else if (CmOnly().Match(note) is { Success: true } only)
            cm = double.Parse(only.Groups["cm"].Value, CultureInfo.InvariantCulture);

        Guid? guid = GuidPattern().Match(note) is { Success: true } g
            && Guid.TryParse(g.Value, out var parsed) ? parsed : null;
        var mrca = MrcaPattern().Match(note) is { Success: true } mr
            ? mr.Groups["mrca"].Value.Trim() : null;
        double? longest = LongestPattern().Match(note) is { Success: true } lg
            ? double.Parse(lg.Groups["cm"].Value, CultureInfo.InvariantCulture) : null;

        // Path: longest "A > B > C" chain in the note.
        var path = note.Split('\n')
            .Select(line => line.Split('>').Select(s => s.Trim().Trim('.', ';'))
                .Where(s => s.Length > 0).ToList())
            .Where(parts => parts.Count >= 3)
            .OrderByDescending(parts => parts.Count)
            .FirstOrDefault() ?? [];

        // Kit owner: "Eleanor 66 cM" / "Eleanor kit: 66 cM" style.
        string? owner = null;
        var ownerMatch = Regex.Match(note,
            @"(?<name>[A-Z][A-Za-z'’.-]+(?:\s+[A-Z][A-Za-z'’.-]+)?)\s+(?:kit\s*)?[:\-]?\s*\d+(?:\.\d+)?\s*cM");
        if (ownerMatch.Success) owner = ownerMatch.Groups["name"].Value.Trim();

        return new ParsedMatchNote(note, cm, segments, longest, guid, owner, mrca,
            path,
            RelationshipPattern().Match(note) is { Success: true } rel
                ? rel.Groups["rel"].Value : null,
            note.Contains("NEEDS INVESTIGATION", StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>Tags + picture status interpretation (black/blue/orange).</summary>
public enum WorkedRole { Unknown, Connector, Match, ConnectorAndMatch }

public sealed record WorkedPersonStatus(
    string PersonLabel,
    PictureStatus Picture,
    WorkedRole Role,
    IReadOnlyList<string> Tags,
    IReadOnlyList<string> Services,
    bool MultiPath,
    string? PictureFileName);

public static class TagsPictureInterpreter
{
    private static readonly (string Token, string Service)[] ServiceTokens =
    [
        ("ancestry", "Ancestry"), ("myheritage", "MyHeritage"),
        ("ftdna", "FTDNA"), ("familytreedna", "FTDNA"),
        ("23andme", "23andMe"), ("gedmatch", "GEDmatch"),
    ];

    public static WorkedPersonStatus Interpret(string personLabel,
        IEnumerable<string>? tags, string? pictureFileName)
    {
        var tagList = (tags ?? []).Select(t => t.Trim())
            .Where(t => t.Length > 0).ToList();
        var pic = (pictureFileName ?? "").ToLowerInvariant();
        var picture = pic.Contains("orange") || pic.Contains("abnormal")
            ? PictureStatus.Orange
            : pic.Contains("blue") || pic.Contains("unplaced")
                ? PictureStatus.Blue
                : pic.Contains("black") || pic.Contains("dna match")
                  || pic.Contains("connector")
                    ? PictureStatus.Black
                    : PictureStatus.Unknown;
        var hasConnector = tagList.Any(t => t.Equals("Connector", StringComparison.OrdinalIgnoreCase))
            || pic.Contains("connector");
        var hasMatch = tagList.Any(t => t.StartsWith("DNA Match", StringComparison.OrdinalIgnoreCase)
                || t.StartsWith("DNA Ancestry", StringComparison.OrdinalIgnoreCase))
            || pic.Contains("dna match") || pic.Contains("dna-match");
        var role = (hasConnector, hasMatch) switch
        {
            (true, true) => WorkedRole.ConnectorAndMatch,
            (true, false) => WorkedRole.Connector,
            (false, true) => WorkedRole.Match,
            _ => WorkedRole.Unknown,
        };
        var services = ServiceTokens
            .Where(s => pic.Contains(s.Token)
                || tagList.Any(t => t.Contains(s.Service, StringComparison.OrdinalIgnoreCase)))
            .Select(s => s.Service).Distinct().ToList();
        return new WorkedPersonStatus(personLabel, picture, role, tagList, services,
            tagList.Any(t => t.Contains("Multi Path", StringComparison.OrdinalIgnoreCase)),
            pictureFileName);
    }

    /// <summary>CSV: person,tags (semicolon-separated),picture. Unknown
    /// columns kept raw.</summary>
    public static ImportResult<WorkedPersonStatus> ImportCsv(string csv, string sourceName)
    {
        var rows = CsvRows.Parse(csv);
        var records = new List<ImportedRecord<WorkedPersonStatus>>();
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "person", "name", "tags", "picture", "picture_file", "profile_picture" };
        foreach (var (row, number) in rows)
        {
            var person = CsvRows.Get(row, "person", CsvRows.Get(row, "name", ""));
            var tags = CsvRows.Get(row, "tags", "")
                .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var picture = CsvRows.Get(row, "picture",
                CsvRows.Get(row, "picture_file", CsvRows.Get(row, "profile_picture", "")));
            records.Add(new ImportedRecord<WorkedPersonStatus>(
                Interpret(person, tags, picture.Length > 0 ? picture : null),
                new ImportProvenance("tags-picture-csv", sourceName, number),
                row, row.Keys.Where(k => !known.Contains(k)).ToList(), []));
        }
        return new ImportResult<WorkedPersonStatus>(records, []);
    }
}

public sealed record AncestryMatchRow(
    Guid? HomeKitId, Guid? MatchKitId, string MatchName,
    double? SharedCentimorgans, int? SegmentCount, double? UnweightedCentimorgans,
    double? LongestSegmentCentimorgans, string? EstimatedRelationship, string? Side);

public sealed record ThruLinesRow(
    Guid? HomeKitId, Guid? MatchKitId, string MatchName, string? Ancestor,
    string? FamilyLine, string? DnaRelationship, string? TreeRelationship,
    double? SharedCentimorgans, int? SegmentCount, double? Confidence,
    int? Meioses, IReadOnlyList<string> ProposedPath, string? TreeName,
    string? TreeOwner, bool Hypothetical = true);

public static partial class CsvImporters
{
    [GeneratedRegex(@"tests/(?<home>[0-9A-Fa-f-]{36})/match/(?<match>[0-9A-Fa-f-]{36})")]
    private static partial Regex AncestryUrl();
    [GeneratedRegex(@"Test\s+(?<guid>[0-9A-Fa-f-]{36})", RegexOptions.IgnoreCase)]
    private static partial Regex FilenameTestGuid();

    private static Guid? ParseGuid(string? s) =>
        Guid.TryParse(s?.Trim(), out var g) ? g : null;
    private static double? ParseDouble(string? s) =>
        double.TryParse(s?.Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out var v) ? v : null;
    private static int? ParseInt(string? s) =>
        int.TryParse(s?.Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out var v) ? v : null;

    public static Guid? HomeKitFromFilename(string fileName) =>
        FilenameTestGuid().Match(fileName) is { Success: true } m
            ? ParseGuid(m.Groups["guid"].Value) : null;

    /// <summary>Ancestry match CSV (also the Python inbox Ancestry shape).
    /// Home kit from argument, URL column, or "Test &lt;guid&gt;" filename.</summary>
    public static ImportResult<AncestryMatchRow> ImportAncestryMatches(
        string csv, string sourceName, Guid? homeKitId = null, string homeKitName = "Home kit")
    {
        homeKitId ??= HomeKitFromFilename(sourceName);
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Match Name", "Shared cM", "Shared Segments", "GUID", "Match GUID",
            "Estimated Relationship", "Possible Relationships", "Match Side", "Side",
            "Unweighted cM", "Longest Segment", "Longest Segment cM", "URL",
            "Family Tree", "Tree Status", "Shared Percentage",
        };
        var records = new List<ImportedRecord<AncestryMatchRow>>();
        var kits = new Dictionary<Guid, KitObservation>();
        var matches = new List<MatchObservation>();
        var warnings = new List<string>();
        if (homeKitId is { } home)
            kits[home] = new KitObservation(home, homeKitName, DnaService.Ancestry, IsHomeKit: true);

        foreach (var (row, number) in CsvRows.Parse(csv))
        {
            var rowWarnings = new List<string>();
            var urlHome = AncestryUrl().Match(CsvRows.Get(row, "URL", ""));
            var rowHome = homeKitId
                ?? (urlHome.Success ? ParseGuid(urlHome.Groups["home"].Value) : null);
            var matchId = ParseGuid(CsvRows.Get(row, "GUID",
                CsvRows.Get(row, "Match GUID", "")))
                ?? (urlHome.Success ? ParseGuid(urlHome.Groups["match"].Value) : null);
            var name = CsvRows.Get(row, "Match Name", "");
            var cm = ParseDouble(CsvRows.Get(row, "Shared cM", ""));
            var segments = ParseInt(CsvRows.Get(row, "Shared Segments", ""));
            if (matchId is null) rowWarnings.Add("Match GUID missing/unparseable; kept raw, no observation created.");
            if (rowHome is null) rowWarnings.Add("Home kit GUID unknown (pass it, URL column, or Test <guid> filename); no observation created.");
            if (cm is null) rowWarnings.Add("Shared cM missing/unparseable; kept raw.");
            var value = new AncestryMatchRow(rowHome, matchId, name, cm, segments,
                ParseDouble(CsvRows.Get(row, "Unweighted cM", "")),
                ParseDouble(CsvRows.Get(row, "Longest Segment cM",
                    CsvRows.Get(row, "Longest Segment", ""))),
                CsvRows.Get(row, "Estimated Relationship",
                    CsvRows.Get(row, "Possible Relationships", "")) is { Length: > 0 } rel ? rel : null,
                CsvRows.Get(row, "Match Side", CsvRows.Get(row, "Side", "")) is { Length: > 0 } side ? side : null);
            records.Add(new ImportedRecord<AncestryMatchRow>(value,
                new ImportProvenance("ancestry-match-csv", sourceName, number),
                row, row.Keys.Where(k => !known.Contains(k)).ToList(), rowWarnings));
            warnings.AddRange(rowWarnings.Select(w => $"Row {number}: {w}"));
            if (rowHome is { } h && matchId is { } mid && cm is { } shared)
            {
                kits.TryAdd(h, new KitObservation(h, homeKitName, DnaService.Ancestry, IsHomeKit: true));
                kits.TryAdd(mid, new KitObservation(mid, name, DnaService.Ancestry));
                matches.Add(new MatchObservation(h, mid, shared, segments ?? 0,
                    DnaService.Ancestry, value.LongestSegmentCentimorgans));
            }
        }
        return new ImportResult<AncestryMatchRow>(records, warnings,
            new DnaObservationSet(kits.Values.ToList(), matches, []));
    }

    /// <summary>ThruLines CSV as exported/worked (real header shape).
    /// Paths are Ancestry proposals: Hypothetical, never proven.</summary>
    public static ImportResult<ThruLinesRow> ImportThruLines(
        string csv, string sourceName, Guid? homeKitId = null, string homeKitName = "Home kit")
    {
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Match Name", "DNA Relationship", "Tree Relationship", "Shared cM",
            "Shared Segments", "Tree Size", "GUID", "URL", "Family Line",
            "Relationship Range", "Confidence", "Meioses", "Age Range", "Location",
            "Gender", "New", "Viewed", "Path", "Tree Name", "Tree Owner",
            "Tree Private", "Source Tree Name", "Source Tree Owner", "Ancestor",
            "Review Status", "Exclusion Scope", "Reason Code", "Rationale", "Create Rule?",
        };
        var records = new List<ImportedRecord<ThruLinesRow>>();
        var kits = new Dictionary<Guid, KitObservation>();
        var matches = new List<MatchObservation>();
        var warnings = new List<string>();
        foreach (var (row, number) in CsvRows.Parse(csv))
        {
            var rowWarnings = new List<string>();
            var url = AncestryUrl().Match(CsvRows.Get(row, "URL", ""));
            var rowHome = homeKitId
                ?? (url.Success ? ParseGuid(url.Groups["home"].Value) : null);
            var matchId = ParseGuid(CsvRows.Get(row, "GUID", ""))
                ?? (url.Success ? ParseGuid(url.Groups["match"].Value) : null);
            var cm = ParseDouble(CsvRows.Get(row, "Shared cM", ""));
            if (matchId is null) rowWarnings.Add("Match GUID missing/unparseable; kept raw.");
            var path = CsvRows.Get(row, "Path", "")
                .Split('>').Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
            var value = new ThruLinesRow(rowHome, matchId,
                CsvRows.Get(row, "Match Name", ""),
                NullIfEmpty(CsvRows.Get(row, "Ancestor", "")),
                NullIfEmpty(CsvRows.Get(row, "Family Line", "")),
                NullIfEmpty(CsvRows.Get(row, "DNA Relationship", "")),
                NullIfEmpty(CsvRows.Get(row, "Tree Relationship", "")),
                cm, ParseInt(CsvRows.Get(row, "Shared Segments", "")),
                ParseDouble(CsvRows.Get(row, "Confidence", "")),
                ParseInt(CsvRows.Get(row, "Meioses", "")),
                path,
                NullIfEmpty(CsvRows.Get(row, "Tree Name", "")),
                NullIfEmpty(CsvRows.Get(row, "Tree Owner", "")));
            records.Add(new ImportedRecord<ThruLinesRow>(value,
                new ImportProvenance("thrulines-csv", sourceName, number),
                row, row.Keys.Where(k => !known.Contains(k)).ToList(), rowWarnings));
            warnings.AddRange(rowWarnings.Select(w => $"Row {number}: {w}"));
            if (rowHome is { } h && matchId is { } mid && cm is { } shared)
            {
                kits.TryAdd(h, new KitObservation(h, homeKitName, DnaService.Ancestry, IsHomeKit: true));
                kits.TryAdd(mid, new KitObservation(mid, value.MatchName, DnaService.Ancestry));
                matches.Add(new MatchObservation(h, mid, shared,
                    value.SegmentCount ?? 0, DnaService.Ancestry));
            }
        }
        return new ImportResult<ThruLinesRow>(records, warnings,
            new DnaObservationSet(kits.Values.ToList(), matches, []));
    }

    private static string? NullIfEmpty(string s) => s.Trim().Length > 0 ? s.Trim() : null;
}

/// <summary>Minimal CSV row parser (quoted cells, BOM tolerant), raw fields kept.</summary>
public static class CsvRows
{
    public static IReadOnlyList<(IReadOnlyDictionary<string, string> Row, int Number)> Parse(string csv)
    {
        var lines = csv.TrimStart('﻿')
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.TrimEnd('\r')).Where(l => !l.StartsWith('#')).ToList();
        if (lines.Count < 2) return [];
        var headers = Split(lines[0]).Select(h => h.Trim()).ToList();
        var result = new List<(IReadOnlyDictionary<string, string>, int)>();
        for (var i = 1; i < lines.Count; i++)
        {
            var cells = Split(lines[i]);
            var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var c = 0; c < headers.Count; c++)
                row[headers[c]] = c < cells.Count ? cells[c].Trim() : "";
            result.Add((row, i + 1));
        }
        return result;
    }

    public static string Get(IReadOnlyDictionary<string, string> row, string key, string fallback) =>
        row.TryGetValue(key, out var v) && v.Length > 0 ? v : fallback;

    public static List<string> Split(string line)
    {
        var cells = new List<string>(); var cell = new System.Text.StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (quoted && ch == '"' && i + 1 < line.Length && line[i + 1] == '"') { cell.Append('"'); i++; }
            else if (ch == '"') quoted = !quoted;
            else if (ch == ',' && !quoted) { cells.Add(cell.ToString()); cell.Clear(); }
            else cell.Append(ch);
        }
        cells.Add(cell.ToString());
        return cells;
    }
}

/// <summary>GEDCOM worked-data interpretation: DNA Markers GUID facts,
/// match notes, picture status, tags. Unknown tags kept raw per person.</summary>
public sealed record GedcomWorkedPerson(
    string XrefId,
    string Name,
    IReadOnlyList<Guid> DnaMarkerGuids,
    IReadOnlyList<ParsedMatchNote> Notes,
    WorkedPersonStatus Status,
    IReadOnlyList<string> RawTags);

public static class GedcomWorkedDataInterpreter
{
    public static ImportResult<GedcomWorkedPerson> InterpretFile(
        string path, ZipPassword? password = null)
    {
        var result = new GedcomReader().Parse(path, password);
        var warnings = result.Issues.Select(i => $"Line {i.LineNumber}: {i.Message}").ToList();
        if (result.Document is null)
            return new ImportResult<GedcomWorkedPerson>([], warnings);
        return Interpret(result.Document, Path.GetFileName(path), warnings);
    }

    public static ImportResult<GedcomWorkedPerson> Interpret(
        GedcomDocument document, string sourceName, List<string>? warnings = null)
    {
        warnings ??= [];
        var records = new List<ImportedRecord<GedcomWorkedPerson>>();
        foreach (var indi in document.Individuals)
        {
            var name = ChildValue(indi, "NAME")?.Replace("/", "").Trim() ?? indi.XrefId ?? "?";
            var guids = new List<Guid>();
            var notes = new List<ParsedMatchNote>();
            var rawTags = new List<string>();
            string? picture = null;
            var tags = new List<string>();
            foreach (var node in Descendants(indi))
            {
                rawTags.Add(node.Tag);
                var value = node.Value ?? "";
                // DNA Markers fact: EVEN + TYPE DNA Markers, GUID in DESC/value.
                if (node.Tag == "TYPE" && value.Contains("DNA Markers", StringComparison.OrdinalIgnoreCase))
                {
                    var desc = node.Parent is null ? null : ChildValue(node.Parent, "DESC");
                    foreach (var text in new[] { desc, node.Parent?.Value })
                        if (text is not null && Guid.TryParse(text.Trim(), out var g))
                            guids.Add(g);
                }
                if (node.Tag is "_DNA" or "DNA" && Guid.TryParse(value.Trim(), out var dg))
                    guids.Add(dg);
                if (node.Tag == "NOTE" && value.Length > 0)
                    notes.Add(MatchNoteParser.Parse(value));
                if (node.Tag == "FILE" && value.Length > 0)
                    picture ??= value;
                if (node.Tag is "_TAG" or "TAG" && value.Length > 0)
                    tags.Add(value);
            }
            var status = TagsPictureInterpreter.Interpret(name, tags, picture);
            var raw = new Dictionary<string, string>
            {
                ["xref"] = indi.XrefId ?? "", ["name"] = name,
                ["picture"] = picture ?? "",
                ["tags"] = string.Join(";", tags),
            };
            records.Add(new ImportedRecord<GedcomWorkedPerson>(
                new GedcomWorkedPerson(indi.XrefId ?? "", name,
                    guids.Distinct().ToList(), notes, status, rawTags.Distinct().ToList()),
                new ImportProvenance("gedcom-worked-data", sourceName),
                raw, rawTags.Distinct().ToList(), []));
        }
        return new ImportResult<GedcomWorkedPerson>(records, warnings);
    }

    internal static string? ChildValue(GedcomNode node, string tag) =>
        node.Children.FirstOrDefault(c => c.Tag == tag)?.Value;

    internal static IEnumerable<GedcomNode> Descendants(GedcomNode node)
    {
        foreach (var child in node.Children)
        {
            yield return child;
            foreach (var d in Descendants(child)) yield return d;
        }
    }
}
