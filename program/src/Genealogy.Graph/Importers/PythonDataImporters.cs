// Python clustering project data (dna-clustering-python): SQLite database
// + inbox CSVs. Schema v1-v6 tables are interpreted where present;
// unknown tables/columns are inventoried raw, never dropped silently.
// Non-GUID service kit ids (e.g. 23andMe hex) stay raw — no GUID invented.
using Genealogy.Dna.TreeBuilder;
using Microsoft.Data.Sqlite;

namespace Genealogy.Graph.Importers;

public sealed record PythonSqliteImport(
    IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyDictionary<string, string?>>> Tables,
    IReadOnlyList<string> UnknownTables,
    DnaObservationSet Observations,
    IReadOnlyList<string> Warnings,
    ImportProvenance Provenance);

public static class PythonSqliteImporter
{
    private static readonly HashSet<string> KnownTables = new(StringComparer.OrdinalIgnoreCase)
    {
        "schema_version", "services", "people", "biological_samples", "profiles",
        "tester_kits", "research_accounts", "service_accounts", "kit_access",
        "import_files", "match_observations", "shared_match_edges", "identity_links",
        "thrulines_imports", "thrulines_suggestions", "thrulines_reviews",
        "thrulines_exclusion_rules", "thrulines_decision_history",
        "birth_events", "birth_event_members", "birth_genetic_groups",
        "birth_genetic_group_members", "kit_identity_links", "ancestral_groups",
        "profile_placements", "cluster_runs", "clusters", "cluster_memberships",
        "tag_events", "tag_witnesses", "sources", "tag_citations", "person_flags",
        "name_variants", "research_log", "sentence_templates",
        "reconstructed_kits", "segment_evidence",
    };

    public static PythonSqliteImport Import(string sqlitePath)
    {
        var warnings = new List<string>();
        var tables = new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, string?>>>(
            StringComparer.OrdinalIgnoreCase);
        using var connection = new SqliteConnection(
            new SqliteConnectionStringBuilder
            {
                DataSource = sqlitePath, Mode = SqliteOpenMode.ReadOnly,
                // No pooling: pooled handles keep the file locked on
                // Windows after dispose, breaking delete/replace of an
                // imported database file.
                Pooling = false,
            }.ToString());
        connection.Open();

        var tableNames = Query(connection,
            "SELECT name FROM sqlite_master WHERE type='table' ORDER BY name")
            .Select(r => r["name"]!).Where(n => !n.StartsWith("sqlite_")).ToList();
        foreach (var table in tableNames)
            tables[table] = Query(connection, $"SELECT * FROM \"{table.Replace("\"", "\"\"")}\"");

        // Observations from tester_kits + profiles + match_observations.
        var serviceById = Rows(tables, "services").ToDictionary(
            r => r.GetValueOrDefault("service_id") ?? "",
            r => ParseService(r.GetValueOrDefault("code") ?? r.GetValueOrDefault("name")));
        var kitGuidByRowId = new Dictionary<string, Guid>();
        var kits = new Dictionary<Guid, KitObservation>();
        foreach (var kit in Rows(tables, "tester_kits"))
        {
            var rawId = kit.GetValueOrDefault("service_kit_id");
            if (!Guid.TryParse(rawId, out var guid))
            {
                warnings.Add(
                    $"tester_kits {kit.GetValueOrDefault("kit_id")}: service_kit_id '{rawId}' " +
                    "is not a GUID; kept raw, no observation kit invented.");
                continue;
            }
            kitGuidByRowId[kit.GetValueOrDefault("kit_id") ?? ""] = guid;
            kits.TryAdd(guid, new KitObservation(guid,
                kit.GetValueOrDefault("tester_label") ?? guid.ToString("D")[..8],
                serviceById.GetValueOrDefault(kit.GetValueOrDefault("service_id") ?? "")));
        }
        var profileGuidByRowId = new Dictionary<string, Guid>();
        foreach (var profile in Rows(tables, "profiles"))
        {
            var rawId = profile.GetValueOrDefault("service_profile_id");
            if (!Guid.TryParse(rawId, out var guid)) continue;
            profileGuidByRowId[profile.GetValueOrDefault("profile_id") ?? ""] = guid;
            kits.TryAdd(guid, new KitObservation(guid,
                profile.GetValueOrDefault("display_name") ?? guid.ToString("D")[..8],
                serviceById.GetValueOrDefault(profile.GetValueOrDefault("service_id") ?? "")));
        }
        var matches = new List<MatchObservation>();
        foreach (var obs in Rows(tables, "match_observations"))
        {
            if (!kitGuidByRowId.TryGetValue(obs.GetValueOrDefault("kit_id") ?? "", out var kitId)
                || !profileGuidByRowId.TryGetValue(obs.GetValueOrDefault("profile_id") ?? "", out var matchId)
                || !double.TryParse(obs.GetValueOrDefault("shared_cm"),
                    System.Globalization.NumberStyles.Any,
                    System.Globalization.CultureInfo.InvariantCulture, out var cm))
            {
                warnings.Add("match_observations row skipped (non-GUID kit/profile or no cM); raw row kept in Tables.");
                continue;
            }
            matches.Add(new MatchObservation(kitId, matchId, cm,
                int.TryParse(obs.GetValueOrDefault("segment_count"), out var seg) ? seg : 0,
                kits.TryGetValue(kitId, out var k) ? k.Service : DnaService.Unknown,
                double.TryParse(obs.GetValueOrDefault("longest_segment_cm"),
                    System.Globalization.NumberStyles.Any,
                    System.Globalization.CultureInfo.InvariantCulture, out var longest)
                    ? longest : null));
        }

        return new PythonSqliteImport(tables,
            tableNames.Where(t => !KnownTables.Contains(t)).ToList(),
            new DnaObservationSet(kits.Values.ToList(), matches, []),
            warnings,
            new ImportProvenance("python-sqlite", Path.GetFileName(sqlitePath)));
    }

    private static IEnumerable<IReadOnlyDictionary<string, string?>> Rows(
        IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyDictionary<string, string?>>> tables,
        string name) =>
        tables.TryGetValue(name, out var rows) ? rows : [];

    private static List<IReadOnlyDictionary<string, string?>> Query(
        SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        var result = new List<IReadOnlyDictionary<string, string?>>();
        while (reader.Read())
        {
            var row = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < reader.FieldCount; i++)
                row[reader.GetName(i)] = reader.IsDBNull(i)
                    ? null
                    : Convert.ToString(reader.GetValue(i),
                        System.Globalization.CultureInfo.InvariantCulture);
            result.Add(row);
        }
        return result;
    }

    internal static DnaService ParseService(string? code) =>
        (code ?? "").Trim().ToLowerInvariant() switch
        {
            "ancestry" or "ancestrydna" => DnaService.Ancestry,
            "myheritage" or "myheritage dna" => DnaService.MyHeritage,
            "ftdna" or "familytreedna" => DnaService.FamilyTreeDna,
            "23andme" => DnaService.TwentyThreeAndMe,
            "gedmatch" => DnaService.Gedmatch,
            _ => DnaService.Unknown,
        };
}

/// <summary>Python inbox CSV classification by headers/filename.
/// Unknown files are quarantined in the result with raw headers —
/// never guessed into a format.</summary>
public enum InboxFileKind
{
    AncestryMatches, ThruLines, TwentyThreeAndMeMatches, SharedMatches,
    GenericDnaCsv, TagsPicture, Unknown,
}

public sealed record InboxFileResult(
    string FileName, InboxFileKind Kind,
    IReadOnlyList<string> Headers, IReadOnlyList<string> Warnings,
    DnaObservationSet? Observations);

public static class PythonInboxImporter
{
    public static InboxFileKind Classify(string fileName, IReadOnlyList<string> headers)
    {
        var h = headers.Select(x => x.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (h.Contains("Ancestor") && h.Contains("Path") && h.Contains("Family Line"))
            return InboxFileKind.ThruLines;
        if (h.Contains("GUID of Match") || h.Contains("Shared cM with Match"))
            return InboxFileKind.SharedMatches;
        if (h.Contains("Match GUID") && h.Contains("Shared Percentage"))
            return InboxFileKind.TwentyThreeAndMeMatches;
        if (h.Contains("kit_guid") && h.Contains("match_guid"))
            return InboxFileKind.GenericDnaCsv;
        if (h.Contains("person") && (h.Contains("tags") || h.Contains("picture")))
            return InboxFileKind.TagsPicture;
        if (h.Contains("Match Name") && h.Contains("Shared cM")
            && (h.Contains("GUID") || h.Contains("Shared Segments")))
            return InboxFileKind.AncestryMatches;
        return InboxFileKind.Unknown;
    }

    public static InboxFileResult ImportFile(string path, Guid? homeKitId = null)
    {
        var fileName = Path.GetFileName(path);
        var csv = File.ReadAllText(path);
        var firstLine = csv.TrimStart('﻿').Split('\n').FirstOrDefault() ?? "";
        var headers = CsvRows.Split(firstLine.TrimEnd('\r')).Select(h => h.Trim()).ToList();
        var kind = Classify(fileName, headers);
        return kind switch
        {
            InboxFileKind.AncestryMatches => Wrap(fileName, kind,
                CsvImporters.ImportAncestryMatches(csv, fileName, homeKitId)),
            InboxFileKind.ThruLines => Wrap(fileName, kind,
                CsvImporters.ImportThruLines(csv, fileName, homeKitId)),
            InboxFileKind.GenericDnaCsv => new InboxFileResult(fileName, kind, headers, [],
                DnaCsvImporter.ImportMatches(csv, homeKitId)),
            InboxFileKind.TwentyThreeAndMeMatches => new InboxFileResult(fileName, kind, headers,
                ["23andMe match ids are not GUIDs; rows kept raw by caller, no GUID invented."], null),
            InboxFileKind.SharedMatches => new InboxFileResult(fileName, kind, headers,
                ["Shared-match export recognised; import via DnaCsvImporter.WithSharedMatches shape or keep raw."], null),
            InboxFileKind.TagsPicture => Wrap(fileName, kind,
                TagsPictureInterpreter.ImportCsv(csv, fileName)),
            _ => new InboxFileResult(fileName, kind, headers,
                ["Unknown format — quarantined, not guessed. Headers kept raw."], null),
        };
    }

    public static IReadOnlyList<InboxFileResult> ImportDirectory(
        string directory, Guid? homeKitId = null) =>
        Directory.EnumerateFiles(directory, "*.csv", SearchOption.TopDirectoryOnly)
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
            .Select(p => ImportFile(p, homeKitId)).ToList();

    private static InboxFileResult Wrap<T>(string fileName, InboxFileKind kind,
        ImportResult<T> result) =>
        new(fileName, kind, [], result.Warnings, result.Observations);
}
