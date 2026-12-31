// Console: GEDCOM counts (default), blind DNA-to-tree demo,
// GEDCOM validator, and GEDCOM editor (safe fixes, new file only).
//   dotnet run --project src/Genealogy.Console -- samples/sample551.ged
//   dotnet run --project src/Genealogy.Console -- dna-demo
//   dotnet run --project src/Genealogy.Console -- validate <file.ged|.gdz|.zip|.ftmb>
//       [--json out.json] [--no-dates] [--no-duplicates] [--no-tags]
//       [--no-pointers] [--no-structure] [--examples 5]
//       [--password-env VAR | --password-prompt]
//   dotnet run --project src/Genealogy.Console -- fix <in.ged|.gdz|.zip|.ftmb> <out.ged|.gdz>
//       [--dry-run] [--strip-tag _APID] [--no-dates] [--no-reciprocity]
//       [--password-env VAR | --password-prompt]  (output is plain,
//       never re-protected silently)
//   dotnet run --project src/Genealogy.Console -- ftm-probe <file.ftm|.ftmb>
//       [--password-env VAR | --password-prompt]
//   dotnet run --project src/Genealogy.Console -- vendor-import <path>
//       [--vendor Tmg|RootsMagic|FamilyHistorian|FamilyTreeMaker]
//       [--password-env VAR | --password-prompt]
//       (TMG/FH project folder, or .rmtree/.ftm/.ftmb/.ged/zip file;
//       counts + loss report only, vendor file never written)
//   dotnet run --project src/Genealogy.Console -- gedmatch-import <export.csv|.tsv>
//       [--kit AB1234567] [--kind OneToMany|OneToOneSegments|Triangulation|SegmentSearch]
//       [--frex out.jsonl]
//       (export files for kits you control only; observations only,
//       raw genotype data refused)
// Passwords are never taken as a plain --password argument (shell
// history / process list), never logged, and cleared after use.
using System.Text.Json;
using Genealogy.Dna.Frex;
using Genealogy.Dna.Gedmatch;
using Genealogy.Dna.TreeBuilder;
using Genealogy.Gedcom.Editing;
using Genealogy.Gedcom.Parsing;
using Genealogy.Gedcom.Validation;
using Genealogy.Graph.Cypher;
using Genealogy.Graph.Importers;
using Genealogy.Graph.Importers.Vendor;

Console.WriteLine("Genealogy Engine");

if (args.Contains("--password"))
{
    Console.Error.WriteLine(
        "--password is refused (shell history/process list leak). "
        + "Use --password-env VAR or --password-prompt.");
    return 2;
}

if (args.Length > 0 && args[0] == "ftm-probe")
{
    if (args.Length < 2)
    {
        Console.Error.WriteLine(
            "Usage: ftm-probe <file.ftm|.ftmb> [--password-env VAR | --password-prompt]");
        return 2;
    }
    using var probePassword = PasswordArg(args);
    try
    {
        var probe = FtmProbe.ProbeFile(args[1], probePassword);
        Console.WriteLine(
            $"{probe.FileName}: {probe.Kind}, {probe.FileSizeBytes} bytes, "
            + $"zip={probe.IsZipContainer}, encrypted={probe.IsEncrypted} "
            + $"({probe.EncryptionSummary})");
        foreach (var entry in probe.Entries)
            Console.WriteLine(
                $"  entry {entry.Name} size={entry.Size} "
                + $"compressed={entry.CompressedSize} "
                + $"encryption={entry.Encryption}"
                + (entry.AesKeySize > 0 ? $"-{entry.AesKeySize}" : ""));
        Console.WriteLine(
            $"Embedded tree: {probe.EmbeddedTreeEntry ?? "none"}; "
            + $"embedded GEDCOM: {probe.EmbeddedGedcomEntry ?? "none"}; "
            + $"media entries {probe.MediaEntryCount} ({probe.MediaBytes} bytes)");
        Console.WriteLine(
            $"SQLite: {probe.IsSqlite}. {probe.SqliteNote}");
        foreach (var table in probe.Tables)
            Console.WriteLine(
                $"  table {table.Name} ({table.Kind}) rows={table.RowCount?.ToString() ?? "?"} "
                + $"columns=[{string.Join(", ", table.Columns)}]");
        Console.WriteLine(
            $"Heuristic people: {probe.HeuristicPersonCount?.ToString() ?? "unknown"}; "
            + $"heuristic families: {probe.HeuristicFamilyCount?.ToString() ?? "unknown"}; "
            + $"full import supported: {probe.FullImportSupported}");
        foreach (var note in probe.Notes)
            Console.WriteLine($"Note: {note}");
        return 0;
    }
    catch (Exception ex) when (ex is EncryptedZipException
                                   or InvalidDataException or IOException)
    {
        Console.Error.WriteLine(ex.Message);
        return 1;
    }
}

if (args.Length > 0 && args[0] == "vendor-import")
{
    if (args.Length < 2)
    {
        Console.Error.WriteLine(
            "Usage: vendor-import <path> [--vendor Tmg|RootsMagic|FamilyHistorian|FamilyTreeMaker] [--password-env VAR | --password-prompt]");
        return 2;
    }
    using var vendorPassword = PasswordArg(args);
    try
    {
        VendorImportResult result;
        if (Directory.Exists(args[1]))
        {
            var isTmg = Directory.EnumerateFiles(args[1])
                .Any(f => f.EndsWith(".pjc",
                    StringComparison.OrdinalIgnoreCase)
                    || f.EndsWith(".dbf",
                        StringComparison.OrdinalIgnoreCase));
            result = isTmg
                ? TmgReader.ReadFolder(args[1])
                : FamilyHistorianReader.ReadProjectFolder(args[1]);
        }
        else
        {
            var bytes = File.ReadAllBytes(args[1]);
            var kind = Enum.TryParse<VendorKind>(
                    StringArg(args, "--vendor"), ignoreCase: true,
                    out var parsed)
                ? parsed
                : VendorImportService.Detect(bytes, args[1])
                    ?? throw new InvalidDataException(
                        "Could not detect vendor format; pass --vendor.");
            result = kind switch
            {
                VendorKind.Tmg => TmgReader.ReadZip(
                    bytes, Path.GetFileName(args[1]), vendorPassword),
                VendorKind.RootsMagic => RootsMagicReader.ReadBytes(
                    bytes, Path.GetFileName(args[1])),
                VendorKind.FamilyHistorian =>
                    FamilyHistorianReader.ReadBytes(
                        bytes, Path.GetFileName(args[1]), vendorPassword),
                _ => FtmVendorReader.ReadBytes(
                    bytes, Path.GetFileName(args[1]), vendorPassword),
            };
        }
        Console.WriteLine(
            $"{result.SourceName} ({result.Vendor}): people "
            + $"{result.People.Count}, families {result.Families.Count}, "
            + $"events {result.Events.Count}, places {result.Places.Count}, "
            + $"living {result.LivingCount}, witnesses "
            + $"{result.WitnessCount}, citations {result.CitationCount}, "
            + $"flags {result.FlagCount}");
        foreach (var loss in result.Loss)
            Console.WriteLine(
                $"Loss [{loss.Category}] x{loss.Count}: {loss.Detail}");
        foreach (var warning in result.Warnings)
            Console.WriteLine($"Note: {warning}");
        return 0;
    }
    catch (Exception ex) when (ex is EncryptedZipException
                                   or InvalidDataException or IOException)
    {
        Console.Error.WriteLine(ex.Message);
        return 1;
    }
}

if (args.Length > 0 && args[0] == "gedmatch-import")
{
    if (args.Length < 2)
    {
        Console.Error.WriteLine(
            "Usage: gedmatch-import <export.csv|.tsv> [--kit AB1234567] "
            + "[--kind OneToMany|OneToOneSegments|Triangulation|SegmentSearch] "
            + "[--frex out.jsonl]");
        return 2;
    }
    try
    {
        var kind = Enum.TryParse<GedmatchExportKind>(
                StringArg(args, "--kind"), ignoreCase: true, out var parsed)
            ? parsed : GedmatchExportKind.Unknown;
        var preview = GedmatchImporter.Preview(
            File.ReadAllBytes(args[1]), Path.GetFileName(args[1]),
            StringArg(args, "--kit"), kind,
            DnaConsentScope.PlacementWork | DnaConsentScope.SegmentExchange,
            DateTimeOffset.UtcNow);
        Console.WriteLine(
            $"{preview.FileName} ({preview.Kind}): matches "
            + $"{preview.Matches.Count}, segments {preview.Segments.Count} "
            + $"({preview.TotalSegmentCm:0.0} cM), kits {preview.KitCount}, "
            + $"rows {preview.RowsRead}, skipped {preview.RowsSkipped}, "
            + $"sha256 {preview.FileSha256[..12]}…");
        foreach (var warning in preview.Warnings)
            Console.WriteLine($"Note: {warning}");
        var store = new GedmatchSegmentStore();
        store.Stage(preview);
        var result = store.Confirm(preview.PreviewId);
        Console.WriteLine(
            $"Confirmed: segments +{result.SegmentsAdded}, duplicates "
            + $"{result.SegmentsDuplicate}, triangulation groups "
            + $"{result.TriangulationGroups}");
        if (StringArg(args, "--frex") is { Length: > 0 } frexPath)
        {
            var jsonl = FrexSegmentExchange.ExportJsonl(
                store.Segments, store.Matches);
            var issues = FrexSegmentExchange.Validate(jsonl);
            if (issues.Count > 0)
            {
                foreach (var issue in issues)
                    Console.Error.WriteLine($"FREX: {issue}");
                return 1;
            }
            File.WriteAllText(frexPath, jsonl);
            Console.WriteLine(
                $"FREX segment observations written: {frexPath} "
                + "(observations only, never raw data)");
        }
        return 0;
    }
    catch (Exception ex) when (ex is InvalidDataException or IOException)
    {
        Console.Error.WriteLine(ex.Message);
        return 1;
    }
}

if (args.Length > 0 && args[0] == "validate")
{
    if (args.Length < 2)
    {
        Console.Error.WriteLine("Usage: validate <file.ged|.gdz|.zip|.ftmb> [--json out.json] [--password-env VAR | --password-prompt]");
        return 2;
    }
    var options = new GedcomValidationOptions
    {
        Dates = !args.Contains("--no-dates"),
        Duplicates = !args.Contains("--no-duplicates"),
        Tags = !args.Contains("--no-tags"),
        Pointers = !args.Contains("--no-pointers"),
        Structure = !args.Contains("--no-structure"),
        MaxExamplesPerRule = IntArg(args, "--examples", 5),
    };
    if (Path.GetExtension(args[1]).Equals(".ftm",
            StringComparison.OrdinalIgnoreCase))
    {
        Console.Error.WriteLine(
            "Bare .ftm is not GEDCOM; use ftm-probe, or export GEDCOM from FTM.");
        return 2;
    }
    GedcomValidationReport report;
    using (var password = PasswordArg(args))
    {
        try
        {
            report = new GedcomStreamValidator()
                .ValidateFile(args[1], options, password);
        }
        catch (Exception ex) when (ex is EncryptedZipException
                                       or InvalidDataException)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }
    PrintValidation(report);
    var jsonPath = StringArg(args, "--json");
    if (jsonPath is not null)
    {
        File.WriteAllText(jsonPath, JsonSerializer.Serialize(
            ValidationDto(report),
            new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"JSON report: {jsonPath}");
    }
    return report.HasErrors ? 1 : 0;
}

if (args.Length > 0 && args[0] == "fix")
{
    if (args.Length < 3)
    {
        Console.Error.WriteLine("Usage: fix <in.ged|.gdz|.zip|.ftmb> <out.ged|.gdz> [--dry-run] [--password-env VAR | --password-prompt]");
        return 2;
    }
    var stripTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    for (var i = 0; i < args.Length - 1; i++)
        if (args[i] == "--strip-tag") stripTags.Add(args[i + 1]);
    var dryRun = args.Contains("--dry-run");
    var fixOptions = new GedcomFixOptions
    {
        NormalizeDates = !args.Contains("--no-dates"),
        FixReciprocity = !args.Contains("--no-reciprocity"),
        SplitLongLines = !args.Contains("--no-split"),
        StripTags = stripTags,
    };
    var validator = new GedcomStreamValidator();
    using var password = PasswordArg(args);
    GedcomValidationReport before;
    GedcomFixReport fix;
    try
    {
        before = validator.ValidateFile(args[1], password: password);
        Console.WriteLine("Before:");
        PrintValidation(before, examples: 0);
        fix = new GedcomFixer().FixFile(args[1], args[2], fixOptions,
            dryRun, password);
    }
    catch (Exception ex) when (ex is EncryptedZipException
                                   or InvalidDataException)
    {
        Console.Error.WriteLine(ex.Message);
        return 1;
    }
    if (fix.InputWasEncrypted)
        Console.WriteLine(
            "Input was password-protected; output is PLAIN "
            + "(not re-protected). Re-protect it yourself if needed.");
    Console.WriteLine(dryRun
        ? $"Dry run — nothing written. {fix.TotalFixes} fixes would apply:"
        : $"Wrote {args[2]} (original untouched). {fix.TotalFixes} fixes applied:");
    foreach (var rule in fix.Rules)
    {
        Console.WriteLine($"  {rule.RuleId}: {rule.Count}");
        foreach (var example in rule.Examples.Take(3))
            Console.WriteLine($"    line {example.LineNumber}: {example.Message}");
    }
    if (!dryRun)
    {
        var after = validator.ValidateFile(args[2]);
        Console.WriteLine("After:");
        PrintValidation(after, examples: 0);
        Console.WriteLine(
            $"Issues {before.TotalIssues} -> {after.TotalIssues} " +
            $"(errors {before.Errors} -> {after.Errors}, " +
            $"warnings {before.Warnings} -> {after.Warnings}, " +
            $"info {before.Infos} -> {after.Infos})");
    }
    return 0;
}

static string? StringArg(string[] args, string name)
{
    var i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}

static int IntArg(string[] args, string name, int fallback) =>
    int.TryParse(StringArg(args, name), out var value) ? value : fallback;

// Password from environment variable or masked prompt. Never
// from a plain argument, never echoed/logged; caller disposes.
static ZipPassword? PasswordArg(string[] args)
{
    var envName = StringArg(args, "--password-env");
    if (envName is not null)
    {
        var value = Environment.GetEnvironmentVariable(envName);
        if (string.IsNullOrEmpty(value))
            throw new InvalidOperationException(
                $"Environment variable {envName} is unset/empty.");
        return ZipPassword.FromString(value);
    }
    if (!args.Contains("--password-prompt")) return null;
    Console.Write("Zip password (input hidden): ");
    var chars = new List<char>();
    while (true)
    {
        var key = Console.ReadKey(intercept: true);
        if (key.Key is ConsoleKey.Enter) break;
        if (key.Key is ConsoleKey.Backspace)
        {
            if (chars.Count > 0) chars.RemoveAt(chars.Count - 1);
            continue;
        }
        if (key.KeyChar != '\0') chars.Add(key.KeyChar);
    }
    Console.WriteLine();
    var password = ZipPassword.FromChars(chars.ToArray());
    chars.Clear();
    return password;
}

static object ValidationDto(GedcomValidationReport report) => new
{
    stats = report.Stats,
    errors = report.Errors,
    warnings = report.Warnings,
    infos = report.Infos,
    totalIssues = report.TotalIssues,
    customTagCounts = report.CustomTagCounts,
    unknownTagCounts = report.UnknownTagCounts,
    rules = report.Rules.Select(r => new
    {
        ruleId = r.RuleId,
        severity = r.Severity.ToString(),
        count = r.Count,
        examples = r.Examples.Select(e => new
        {
            e.LineNumber, e.Xref, e.Message,
        }).ToArray(),
    }).ToArray(),
};

static void PrintValidation(GedcomValidationReport report, int examples = 3)
{
    var s = report.Stats;
    Console.WriteLine(
        $"Lines {s.Lines}, individuals {s.Individuals}, families {s.Families}, " +
        $"GEDCOM {s.GedcomVersion ?? "?"}, CHAR {s.Charset ?? "?"}, SOUR {s.Source ?? "?"}");
    Console.WriteLine(
        $"DNA Markers events {s.DnaMarkersEvents}, GUIDs {s.DnaMarkersGuids} " +
        $"({s.DnaMarkersUniqueGuids} unique), _DNA GUIDs {s.DnaTagGuids}");
    Console.WriteLine(
        $"Errors {report.Errors}, warnings {report.Warnings}, " +
        $"info {report.Infos}, total {report.TotalIssues}");
    foreach (var rule in report.Rules)
    {
        Console.WriteLine($"  [{rule.Severity}] {rule.RuleId}: {rule.Count}");
        foreach (var example in rule.Examples.Take(examples))
            Console.WriteLine(
                $"    line {example.LineNumber} {example.Xref}: {example.Message}");
    }
    if (report.CustomTagCounts.Count > 0)
        Console.WriteLine("  Custom tags: " + string.Join(", ",
            report.CustomTagCounts.OrderByDescending(t => t.Value)
                .Select(t => $"{t.Key} x{t.Value}")));
}

if (args.Length > 0 && args[0] == "dna-demo")
{
    // Synthetic data only. Blind: kit names/GUIDs + match observations.
    var observations = SyntheticSample.Build();
    var build = new DnaTreeBuilder().Build(SyntheticSample.Home, observations);

    Console.WriteLine($"Clusters: {build.Clusters.Count}");
    foreach (var c in build.Clusters)
        Console.WriteLine($"  {c.ClusterId[..24]}… members={c.MemberKitIds.Count} " +
            $"density={c.Density:0.00} home={c.ContainsHomeKit} " +
            $"[{string.Join(", ", c.MemberKitIds.Select(observations.NameOf))}]");

    Console.WriteLine($"Placements (placed != accepted): {build.Placements.Count}");
    foreach (var p in build.Placements)
    {
        Console.WriteLine($"  {p.MatchKitName}: {p.SharedCentimorgans:0} cM/{p.SegmentCount} seg, " +
            $"best={p.BestCandidate?.Name}, tier={p.Tier}, state={p.State}, confidence={p.Confidence:0.00}");
        Console.WriteLine($"    path: {string.Join(" -> ", p.MatchSidePathNodeIds.Select(build.LabelOf))}");
        foreach (var e in p.Evidence) Console.WriteLine($"    evidence [{e.Kind}] {e.Description}");
    }

    Console.WriteLine($"Proposed people: {build.ProposedPeople.Count}, proposed edges: {build.ProposedEdges.Count}");

    // Review gate demo: approve the strongest, reject none, show credits.
    var review = new ProposalReview(build);
    var strongest = build.Placements.OrderByDescending(p => p.Confidence).First();
    var approval = review.Approve(strongest.PlacementId, "demo approval");
    Console.WriteLine($"Approved {strongest.MatchKitName}: state={strongest.State}, " +
        $"reconstructed kits credited={approval.ReconstructedKits.Count} " +
        $"({string.Join(", ", approval.ReconstructedKits.Select(k => k.DisplayLabel))})");

    var graph = new CypherGraph().AddTreeBuild(build, observations);
    var result = new CypherExecutor(graph).Execute(
        "MATCH (p:Proposal)-[:PLACEMENT_FOR]->(k:Kit) WHERE p.confidence > 0.4 RETURN p.matchKitName AS kit, p.tier AS tier");
    Console.WriteLine($"Cypher proposals confidence>0.4: {result.Rows.Count}");
    foreach (var row in result.Rows) Console.WriteLine($"  {row["kit"]} ({row["tier"]})");
    return 0;
}

var path = args.Length > 0 ? args[0] : "samples/sample551.ged";
using var countsPassword = PasswordArg(args);
var gedcom = new GedcomReader().Parse(path, countsPassword);
Console.WriteLine($"Issues: {gedcom.Issues.Count}");
Console.WriteLine($"Individuals: {gedcom.Document?.Individuals.Count() ?? 0}");
Console.WriteLine($"Families: {gedcom.Document?.Families.Count() ?? 0}");

return 0;
