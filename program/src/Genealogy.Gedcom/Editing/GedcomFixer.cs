// GEDCOM editor / safe automated fixes (2026-12-29, Project author:
// "and a gedcom editor so those can be fixed").
// Rules: preview/dry-run counts grouped like the validator before
// writing; the original is NEVER overwritten (output must be a
// different path); ambiguous cases are reported, not guessed
// (duplicate xref records removed only when byte-identical after
// trailing-space trim; FAMS with no HUSB/WIFE slot is reported,
// not assigned a role). Two streaming passes: pass 1 collects
// record hashes, family links and insertion points; pass 2 writes.
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.IO.Compression;
using Genealogy.Gedcom.Parsing;
using Genealogy.Gedcom.Validation;

namespace Genealogy.Gedcom.Editing;

public sealed record GedcomFixOptions
{
    public bool TrimTrailingSpaces { get; init; } = true;
    public bool RemoveBlankLines { get; init; } = true;
    public bool SplitLongLines { get; init; } = true;
    public bool FixLevelJumps { get; init; } = true;
    public bool AddMissingTrlr { get; init; } = true;
    public bool RemoveIdenticalDuplicateRecords { get; init; } = true;
    public bool NormalizeDates { get; init; } = true;
    public bool StripInvalidCharacters { get; init; } = true;
    public bool FixReciprocity { get; init; } = true;
    /// <summary>Tags (with subtrees) to remove, e.g. _APID. Opt-in.</summary>
    public IReadOnlySet<string> StripTags { get; init; } =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    public int MaxExamplesPerRule { get; init; } = 50;
}

public sealed record GedcomFixExample(string RuleId, int LineNumber, string Message);

public sealed record GedcomFixRuleCount(
    string RuleId, long Count, IReadOnlyList<GedcomFixExample> Examples);

public sealed class GedcomFixReport
{
    private readonly Dictionary<string, (long Count, List<GedcomFixExample> Examples)>
        _rules = new(StringComparer.Ordinal);
    private readonly int _maxExamples;

    internal GedcomFixReport(int maxExamples) =>
        _maxExamples = Math.Max(0, maxExamples);

    public bool DryRun { get; internal set; }
    /// <summary>Input container was password-protected.</summary>
    public bool InputWasEncrypted { get; internal set; }
    /// <summary>Fixed output is always plain (never re-protected
    /// silently); re-protect it yourself if it must stay protected.</summary>
    public bool OutputIsProtected => false;
    public long LinesIn { get; internal set; }
    public long LinesOut { get; internal set; }

    public IReadOnlyList<GedcomFixRuleCount> Rules => _rules
        .OrderByDescending(r => r.Value.Count)
        .ThenBy(r => r.Key, StringComparer.Ordinal)
        .Select(r => new GedcomFixRuleCount(r.Key, r.Value.Count, r.Value.Examples))
        .ToArray();

    public long TotalFixes => _rules.Values.Sum(r => r.Count);
    public long CountOf(string ruleId) =>
        _rules.TryGetValue(ruleId, out var r) ? r.Count : 0;

    internal void Add(string ruleId, int lineNumber, string message)
    {
        if (!_rules.TryGetValue(ruleId, out var entry))
        {
            entry = (0, []);
            _rules[ruleId] = entry;
        }
        if (entry.Examples.Count < _maxExamples)
            entry.Examples.Add(new GedcomFixExample(ruleId, lineNumber, message));
        _rules[ruleId] = (entry.Count + 1, entry.Examples);
    }
}

public sealed partial class GedcomFixer
{
    [GeneratedRegex(@"^(\d{1,2}) (?:(@[^ ]+@) )?([A-Za-z0-9_]+)(?: (.*))?$")]
    private static partial Regex LineRegex();

    private sealed class Scan
    {
        public HashSet<int> SkipRecordStarts { get; } = [];
        public Dictionary<int, List<string>> InsertAfterLine { get; } = [];
        public bool HasTrlr;
        public bool Is70;
        public long Lines;
    }

    /// <summary>
    /// Fix inputPath into outputPath. Throws if the paths are the
    /// same file — the original is never overwritten. Dry-run writes
    /// nothing and only counts.
    /// </summary>
    public GedcomFixReport FixFile(
        string inputPath, string outputPath,
        GedcomFixOptions? options = null, bool dryRun = false,
        ZipPassword? password = null)
    {
        options ??= new GedcomFixOptions();
        if (!dryRun && string.Equals(
                Path.GetFullPath(inputPath), Path.GetFullPath(outputPath),
                StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException(
                "Output must be a new file; the original GEDCOM is never overwritten.");
        var report = new GedcomFixReport(options.MaxExamplesPerRule)
        {
            DryRun = dryRun,
        };
        report.InputWasEncrypted = GedcomContainer.IsEncrypted(inputPath);
        var scan = ScanFile(inputPath, options, report, password);
        report.LinesIn = scan.Lines;
        if (dryRun)
        {
            Transform(inputPath, Stream.Null, options, scan, report, password);
            return report;
        }
        var outExt = Path.GetExtension(outputPath);
        if (outExt.Equals(".gdz", StringComparison.OrdinalIgnoreCase)
            || outExt.Equals(".zip", StringComparison.OrdinalIgnoreCase))
        {
            // GEDZIP out: fixed gedcom.ged entry + media/other
            // entries copied from the input container unchanged.
            using var file = File.Create(outputPath);
            using var archive = new ZipArchive(file,
                ZipArchiveMode.Create);
            var entry = archive.CreateEntry("gedcom.ged",
                CompressionLevel.Optimal);
            using (var entryStream = entry.Open())
                Transform(inputPath, entryStream, options, scan, report, password);
            GedcomContainer.CopyOtherEntries(inputPath, archive, password);
        }
        else
        {
            using var output = File.Create(outputPath);
            Transform(inputPath, output, options, scan, report, password);
        }
        return report;
    }

    private static Scan ScanFile(
        string path, GedcomFixOptions options, GedcomFixReport report,
        ZipPassword? password)
    {
        var scan = new Scan();
        var recordHashes = new Dictionary<string, string>(StringComparer.Ordinal);
        var recordEndLine = new Dictionary<string, int>(StringComparer.Ordinal);
        var peopleFamc = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var peopleFams = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var famChildren = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var famSpouses = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        string? recordTag = null;
        string? recordXref = null;
        var recordStart = 0;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        void FinishRecord()
        {
            // Always reset: an xref-less record (HEAD) must not
            // pollute the next record's hash, or its identical
            // duplicate later hashes differently and is kept.
            var digest = Convert.ToHexString(hash.GetHashAndReset());
            if (recordXref is null) return;
            recordEndLine[recordXref] = (int)scan.Lines;
            if (recordHashes.TryGetValue(recordXref, out var first))
            {
                if (options.RemoveIdenticalDuplicateRecords
                    && digest == first)
                {
                    scan.SkipRecordStarts.Add(recordStart);
                    report.Add("FIX-DUPLICATE-RECORD", recordStart,
                        $"Removed identical duplicate record {recordXref}");
                }
                else
                {
                    report.Add("FIX-DUPLICATE-RECORD-KEPT", recordStart,
                        $"Duplicate record {recordXref} differs from the first; kept (not guessed)");
                }
            }
            else
            {
                recordHashes[recordXref] = digest;
            }
        }

        foreach (var (lineNo, raw) in ReadLines(path, password))
        {
            scan.Lines = lineNo;
            var match = LineRegex().Match(raw.TrimEnd());
            var level = match.Success
                ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)
                : -1;
            if (level == 0)
            {
                // Previous record ended on the line before this one.
                var savedLines = scan.Lines;
                scan.Lines = lineNo - 1;
                FinishRecord();
                scan.Lines = savedLines;
                recordTag = match.Groups[3].Value.ToUpperInvariant();
                recordXref = match.Groups[2].Success
                    ? match.Groups[2].Value : null;
                recordStart = lineNo;
                if (recordTag == "TRLR") scan.HasTrlr = true;
            }
            hash.AppendData(Encoding.UTF8.GetBytes(raw.TrimEnd() + "\n"));

            if (recordTag == "HEAD" && level == 2 && match.Success
                && match.Groups[3].Value.Equals("VERS",
                    StringComparison.OrdinalIgnoreCase)
                && match.Groups[4].Success
                && match.Groups[4].Value.Trim().StartsWith("7",
                    StringComparison.Ordinal))
                scan.Is70 = true;
            if (level != 1 || recordXref is null || !match.Success) continue;
            var tag = match.Groups[3].Value.ToUpperInvariant();
            var value = match.Groups[4].Success
                ? match.Groups[4].Value.Trim() : null;
            if (value is null
                || value.Equals("@VOID@", StringComparison.OrdinalIgnoreCase))
                continue;
            if (recordTag == "INDI" && tag == "FAMC")
                AddTo(peopleFamc, recordXref, value);
            else if (recordTag == "INDI" && tag == "FAMS")
                AddTo(peopleFams, recordXref, value);
            else if (recordTag == "FAM" && tag == "CHIL")
                AddToList(famChildren, recordXref, value);
            else if (recordTag == "FAM" && tag is "HUSB" or "WIFE")
                AddToList(famSpouses, recordXref, value);
        }
        FinishRecord();

        if (options.FixReciprocity)
        {
            void Insert(string xref, string line, string why)
            {
                if (!recordEndLine.TryGetValue(xref, out var end)) return;
                if (!scan.InsertAfterLine.TryGetValue(end, out var list))
                    scan.InsertAfterLine[end] = list = [];
                if (list.Contains(line)) return;
                list.Add(line);
                report.Add("FIX-RECIPROCITY", end, why);
            }

            foreach (var (fam, children) in famChildren)
                foreach (var child in children)
                    if (!peopleFamc.TryGetValue(child, out var famc)
                        || !famc.Contains(fam))
                        Insert(child, $"1 FAMC {fam}",
                            $"Added missing FAMC {fam} to {child}");
            foreach (var (fam, spouses) in famSpouses)
                foreach (var spouse in spouses)
                    if (!peopleFams.TryGetValue(spouse, out var fams)
                        || !fams.Contains(fam))
                        Insert(spouse, $"1 FAMS {fam}",
                            $"Added missing FAMS {fam} to {spouse}");
            foreach (var (person, famcs) in peopleFamc)
                foreach (var fam in famcs)
                    if (!famChildren.TryGetValue(fam, out var children)
                        || !children.Contains(person))
                        Insert(fam, $"1 CHIL {person}",
                            $"Added missing CHIL {person} to {fam}");
            foreach (var (person, famss) in peopleFams)
                foreach (var fam in famss)
                    if (!famSpouses.TryGetValue(fam, out var spouses)
                        || !spouses.Contains(person))
                        report.Add("FIX-RECIPROCITY-UNFIXED", 0,
                            $"{person} has FAMS {fam} but is not HUSB/WIFE there; role not guessed");
        }
        return scan;
    }

    private static void Transform(
        string inputPath, Stream output, GedcomFixOptions options,
        Scan scan, GedcomFixReport report, ZipPassword? password)
    {
        using var writer = new StreamWriter(output, new UTF8Encoding(false),
            bufferSize: 1 << 16, leaveOpen: true)
        {
            NewLine = "\n",
        };
        long linesOut = 0;
        void Write(string line)
        {
            writer.WriteLine(line);
            linesOut++;
        }

        var prevLevel = -1;
        void EmitInserts(int atLine)
        {
            if (!scan.InsertAfterLine.TryGetValue(atLine, out var inserts))
                return;
            foreach (var insert in inserts) Write(insert);
            prevLevel = 1;
        }
        var skipUntilLevel0 = false;
        var stripDepth = -1; // level of stripped tag; skip deeper lines

        foreach (var (lineNo, rawOriginal) in ReadLines(inputPath, password))
        {
            var raw = rawOriginal;
            var match = LineRegex().Match(raw.TrimEnd());
            var level = match.Success
                ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)
                : -1;

            if (level == 0) skipUntilLevel0 = scan.SkipRecordStarts.Contains(lineNo);
            if (skipUntilLevel0) continue;

            if (string.IsNullOrWhiteSpace(raw))
            {
                if (options.RemoveBlankLines)
                {
                    report.Add("FIX-BLANK-LINE", lineNo, "Removed blank line");
                    continue;
                }
                Write("");
                continue;
            }

            if (stripDepth >= 0)
            {
                if (level > stripDepth) continue;
                stripDepth = -1;
            }

            if (!match.Success)
            {
                // Malformed lines are kept as-is (reported by validator).
                Write(options.TrimTrailingSpaces ? raw.TrimEnd() : raw);
                continue;
            }

            var xref = match.Groups[2].Success ? match.Groups[2].Value : null;
            var tag = match.Groups[3].Value.ToUpperInvariant();
            var value = match.Groups[4].Success ? match.Groups[4].Value : null;

            if (options.StripTags.Contains(tag))
            {
                stripDepth = level;
                report.Add("FIX-STRIP-TAG", lineNo,
                    $"Removed {tag} (with subtree)");
                EmitInserts(lineNo);
                continue;
            }

            if (options.StripInvalidCharacters && value is not null
                && value.Any(IsInvalid))
            {
                value = new string(value.Where(c => !IsInvalid(c)).ToArray());
                report.Add("FIX-INVALID-CHAR", lineNo,
                    $"Stripped invalid character(s) from {tag}");
            }

            if (options.NormalizeDates && tag == "DATE" && value is not null
                && GedcomDateValueParser.TryParse(value, out var date)
                && date is not null
                && !string.Equals(value.Trim(), date.Normalized,
                    StringComparison.Ordinal))
            {
                report.Add("FIX-DATE-FORMAT", lineNo,
                    $"Normalized DATE '{value.Trim()}' to '{date.Normalized}'");
                value = date.Normalized;
            }

            if (options.FixLevelJumps && prevLevel >= 0
                && level > prevLevel + 1)
            {
                report.Add("FIX-LEVEL-JUMP", lineNo,
                    $"Clamped level {level} to {prevLevel + 1} on {tag}");
                level = prevLevel + 1;
            }

            var line = Build(level, xref, tag, value);
            if (options.TrimTrailingSpaces && raw.EndsWith(' '))
                report.Add("FIX-TRAILING-SPACE", lineNo,
                    "Trimmed trailing space(s)");

            if (options.SplitLongLines && !scan.Is70 && line.Length > 255 && value is not null)
            {
                var chunks = SplitValue(level, xref, tag, value);
                report.Add("FIX-SPLIT-LONG-LINE", lineNo,
                    $"Split {line.Length}-character {tag} line with CONC");
                foreach (var chunk in chunks) Write(chunk);
            }
            else
            {
                Write(line);
            }
            prevLevel = level;

            EmitInserts(lineNo);
        }

        if (!scan.HasTrlr && options.AddMissingTrlr)
        {
            Write("0 TRLR");
            report.Add("FIX-ADD-TRLR", (int)scan.Lines, "Added missing TRLR");
        }
        writer.Flush();
        report.LinesOut = linesOut;
    }

    private static IEnumerable<string> SplitValue(
        int level, string? xref, string tag, string value)
    {
        var prefix = Build(level, xref, tag, "");
        var room = Math.Max(1, 255 - prefix.Length);
        var first = Take(value, room);
        yield return prefix + first;
        var rest = value[first.Length..];
        var concPrefix = $"{level + 1} CONC ";
        var concRoom = Math.Max(1, 255 - concPrefix.Length);
        while (rest.Length > 0)
        {
            var chunk = Take(rest, concRoom);
            yield return concPrefix + chunk;
            rest = rest[chunk.Length..];
        }
    }

    private static string Take(string value, int count)
    {
        if (value.Length <= count) return value;
        var take = count;
        if (char.IsHighSurrogate(value[take - 1])) take--;
        return value[..Math.Max(1, take)];
    }

    private static string Build(int level, string? xref, string tag, string? value)
    {
        var sb = new StringBuilder();
        sb.Append(level).Append(' ');
        if (xref is not null) sb.Append(xref).Append(' ');
        sb.Append(tag);
        if (!string.IsNullOrEmpty(value)) sb.Append(' ').Append(value);
        return sb.ToString();
    }

    private static bool IsInvalid(char c) =>
        (c < ' ' && c != '\t') || c == '�';

    private static IEnumerable<(int LineNo, string Raw)> ReadLines(
        string path, ZipPassword? password)
    {
        using var stream = GedcomContainer.OpenGedcom(path, password);
        using var reader = new StreamReader(stream, Encoding.UTF8,
            detectEncodingFromByteOrderMarks: true, bufferSize: 1 << 16);
        var lineNo = 0;
        string? line;
        while ((line = reader.ReadLine()) is not null)
            yield return (++lineNo, line);
    }

    private static void AddTo(
        Dictionary<string, HashSet<string>> map, string key, string value)
    {
        if (!map.TryGetValue(key, out var set))
            map[key] = set = new HashSet<string>(StringComparer.Ordinal);
        set.Add(value);
    }

    private static void AddToList(
        Dictionary<string, List<string>> map, string key, string value)
    {
        if (!map.TryGetValue(key, out var list))
            map[key] = list = [];
        list.Add(value);
    }
}
