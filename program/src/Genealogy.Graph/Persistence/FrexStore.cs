// Persistence (2026-12-31): SQLite is a local store only. The canonical
// exchange form stays database-independent FREX JSONL: every row holds
// one FREX record as JSON, export writes those records as JSONL, and
// import reads JSONL back. No vendor schema is the truth; deleting the
// .db and re-importing the .frex.jsonl restores the same records.
// Imports survive restart: tree, places (reference + local overlay),
// workbench assertions/negative evidence/DNA alignment, and DNA
// observations (never raw DNA) all round-trip through the store.
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Genealogy.Dna.Gedmatch;
using Genealogy.Graph.Importers;
using Genealogy.Graph.Places;
using Genealogy.Graph.Workbench;
using Microsoft.Data.Sqlite;

namespace Genealogy.Graph.Persistence;

public sealed record FrexStoreStatus(
    string Path, int SchemaVersion, long FileBytes,
    IReadOnlyDictionary<string, int> Counts, string? TreeSource,
    DateTimeOffset? LastImportUtc);

public sealed record FrexImportReport(
    int Records, IReadOnlyDictionary<string, int> Counts,
    IReadOnlyList<string> Warnings);

/// <summary>
/// SQLite-backed FREX record store. One table per record family, each
/// row = one canonical FREX JSON record (type + id + fields). Schema
/// migrations are versioned with PRAGMA user_version and applied in
/// order on open; a newer-than-supported database is refused, never
/// silently downgraded.
/// </summary>
public sealed class FrexStore : IDisposable
{
    public const int CurrentSchemaVersion = 4;

    private static readonly string[] Tables =
    [
        "people", "families", "assertions", "negative_evidence",
        "dna_alignments", "places", "place_tombstones",
        "segment_observations", "match_observations",
        "dna_kits", "ancestry_match_observations",
        "shared_match_observations", "manual_people", "kit_access",
    ];

    private static readonly Dictionary<string, string> TypeToTable = new()
    {
        ["person"] = "people",
        ["family"] = "families",
        ["assertion"] = "assertions",
        ["negativeEvidence"] = "negative_evidence",
        ["dnaAlignment"] = "dna_alignments",
        ["place"] = "places",
        ["placeTombstone"] = "place_tombstones",
        ["segmentObservation"] = "segment_observations",
        ["matchObservation"] = "match_observations",
        ["dnaKit"] = "dna_kits",
        ["ancestryMatchObservation"] = "ancestry_match_observations",
        ["sharedMatchObservation"] = "shared_match_observations",
        ["manualPerson"] = "manual_people",
        ["kitAccess"] = "kit_access",
    };

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly SqliteConnection _db;
    public string Path { get; }

    private FrexStore(string path, SqliteConnection db)
    {
        Path = path;
        _db = db;
    }

    public static FrexStore Open(string path)
    {
        var full = System.IO.Path.GetFullPath(path);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        var db = new SqliteConnection(
            $"Data Source={full};Mode=ReadWriteCreate;Cache=Shared");
        db.Open();
        try
        {
            Exec(db, "PRAGMA journal_mode=WAL; PRAGMA foreign_keys=ON;");
            Migrate(db);
            return new FrexStore(full, db);
        }
        catch
        {
            db.Dispose();
            throw;
        }
    }

    // ---- migrations -------------------------------------------------

    private static void Migrate(SqliteConnection db)
    {
        var version = Convert.ToInt32(Scalar(db, "PRAGMA user_version;"));
        if (version > CurrentSchemaVersion)
            throw new InvalidDataException(
                $"Store schema v{version} is newer than supported v{CurrentSchemaVersion}; refusing to open (no silent downgrade).");
        if (version < 1)
        {
            using var tx = db.BeginTransaction();
            foreach (var t in Tables)
                Exec(db, tx, $"""
                    CREATE TABLE IF NOT EXISTS {t} (
                        id TEXT PRIMARY KEY,
                        frex_json TEXT NOT NULL,
                        updated_utc TEXT NOT NULL);
                    """);
            Exec(db, tx, """
                CREATE TABLE IF NOT EXISTS meta (
                    key TEXT PRIMARY KEY, value TEXT NOT NULL);
                """);
            Exec(db, tx, "PRAGMA user_version=1;");
            tx.Commit();
            version = 1;
        }
        if (version < 2)
        {
            using var tx = db.BeginTransaction();
            Exec(db, tx, """
                CREATE TABLE IF NOT EXISTS imports (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    source TEXT NOT NULL,
                    kind TEXT NOT NULL,
                    records INTEGER NOT NULL,
                    imported_utc TEXT NOT NULL);
                CREATE INDEX IF NOT EXISTS ix_imports_utc ON imports(imported_utc);
                """);
            Exec(db, tx, "PRAGMA user_version=2;");
            tx.Commit();
            version = 2;
        }
        if (version < 3)
        {
            // Ancestry multi-kit observations: kits (owner/manager/
            // permission meta), dated match + shared-match rows.
            using var tx = db.BeginTransaction();
            foreach (var t in new[]
                     {
                         "dna_kits", "ancestry_match_observations",
                         "shared_match_observations",
                     })
                Exec(db, tx, $"""
                    CREATE TABLE IF NOT EXISTS {t} (
                        id TEXT PRIMARY KEY,
                        frex_json TEXT NOT NULL,
                        updated_utc TEXT NOT NULL);
                    """);
            Exec(db, tx, "PRAGMA user_version=3;");
            tx.Commit();
            version = 3;
        }
        if (version < 4)
        {
            // Manual person entry + kit-access records.
            using var tx = db.BeginTransaction();
            foreach (var t in new[] { "manual_people", "kit_access" })
                Exec(db, tx, $"""
                    CREATE TABLE IF NOT EXISTS {t} (
                        id TEXT PRIMARY KEY,
                        frex_json TEXT NOT NULL,
                        updated_utc TEXT NOT NULL);
                    """);
            Exec(db, tx, "PRAGMA user_version=4;");
            tx.Commit();
        }
    }

    public int SchemaVersion =>
        Convert.ToInt32(Scalar(_db, "PRAGMA user_version;"));

    // ---- generic record IO ------------------------------------------

    private void Put(string table, string id, JsonObject record, SqliteTransaction? tx = null)
    {
        using var cmd = _db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = $"""
            INSERT INTO {table} (id, frex_json, updated_utc)
            VALUES ($id, $json, $now)
            ON CONFLICT(id) DO UPDATE SET frex_json=$json, updated_utc=$now;
            """;
        cmd.Parameters.AddWithValue("$id", id);
        cmd.Parameters.AddWithValue("$json", record.ToJsonString());
        cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("o"));
        cmd.ExecuteNonQuery();
    }

    private List<JsonObject> All(string table)
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = $"SELECT frex_json FROM {table} ORDER BY id;";
        using var reader = cmd.ExecuteReader();
        var rows = new List<JsonObject>();
        while (reader.Read())
            rows.Add(JsonNode.Parse(reader.GetString(0))!.AsObject());
        return rows;
    }

    private void ReplaceAll(string table, IEnumerable<(string Id, JsonObject Record)> rows)
    {
        using var tx = _db.BeginTransaction();
        Exec(_db, tx, $"DELETE FROM {table};");
        foreach (var (id, record) in rows) Put(table, id, record, tx);
        tx.Commit();
    }

    private static JsonObject Record<T>(string type, string id, T value)
    {
        var node = JsonSerializer.SerializeToNode(value, Json)!.AsObject();
        var record = new JsonObject { ["type"] = type, ["id"] = id };
        foreach (var (key, child) in node)
            record[key] = child?.DeepClone();
        return record;
    }

    private static T Read<T>(JsonObject record)
    {
        var copy = record.DeepClone().AsObject();
        copy.Remove("type");
        copy.Remove("id");
        return copy.Deserialize<T>(Json)
               ?? throw new InvalidDataException($"Bad FREX record for {typeof(T).Name}.");
    }

    private void SetMeta(string key, string value)
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = """
            INSERT INTO meta (key, value) VALUES ($k, $v)
            ON CONFLICT(key) DO UPDATE SET value=$v;
            """;
        cmd.Parameters.AddWithValue("$k", key);
        cmd.Parameters.AddWithValue("$v", value);
        cmd.ExecuteNonQuery();
    }

    private string? GetMeta(string key)
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = "SELECT value FROM meta WHERE key=$k;";
        cmd.Parameters.AddWithValue("$k", key);
        return cmd.ExecuteScalar() as string;
    }

    private void LogImport(string source, string kind, int records)
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = """
            INSERT INTO imports (source, kind, records, imported_utc)
            VALUES ($s, $k, $r, $now);
            """;
        cmd.Parameters.AddWithValue("$s", source);
        cmd.Parameters.AddWithValue("$k", kind);
        cmd.Parameters.AddWithValue("$r", records);
        cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("o"));
        cmd.ExecuteNonQuery();
        SetMeta("lastImportUtc", DateTimeOffset.UtcNow.ToString("o"));
    }

    // ---- tree: people + families ------------------------------------

    /// <summary>Persist an imported tree; replaces prior people/families.</summary>
    public void SaveTree(RealTreeLoadResult tree)
    {
        ReplaceAll("people", tree.People.Select(p =>
            (p.XrefId, Record("person", p.XrefId, p))));
        ReplaceAll("families", tree.Families.Select(f =>
            (f.XrefId, Record("family", f.XrefId, f))));
        SetMeta("tree", JsonSerializer.Serialize(new
        {
            tree.SourceName, tree.IsSample, tree.Warnings, tree.Provenance,
        }, Json));
        LogImport(tree.SourceName, "tree", tree.People.Count + tree.Families.Count);
    }

    /// <summary>Tree as last imported, or null when nothing stored yet.</summary>
    public RealTreeLoadResult? LoadTree()
    {
        var meta = GetMeta("tree");
        if (meta is null) return null;
        var head = JsonNode.Parse(meta)!.AsObject();
        var people = All("people").Select(Read<RealTreePerson>).ToList();
        var families = All("families").Select(Read<RealTreeFamily>).ToList();
        return new RealTreeLoadResult(
            head["sourceName"]!.GetValue<string>(),
            head["isSample"]!.GetValue<bool>(),
            people, families,
            head["warnings"].Deserialize<List<string>>(Json) ?? [],
            head["provenance"].Deserialize<ImportProvenance>(Json)
                ?? new ImportProvenance("frex-store", "restored"));
    }

    // ---- places: reference base + local overlay ----------------------

    /// <summary>Places revision: main program and frex-places share
    /// one store; a stale writer is refused, never silently merged.</summary>
    public long PlacesRevision =>
        long.TryParse(GetMeta("placesRevision"), out var r) ? r : 0;

    public void SavePlaces(PlaceDatabase db, long? expectedRevision = null)
    {
        if (expectedRevision is { } expected && expected != PlacesRevision)
            throw new InvalidOperationException(
                $"Places changed in another program (revision {PlacesRevision}, "
                + $"you loaded {expected}); reload before saving — no divergence.");
        SetMeta("placesRevision", (PlacesRevision + 1).ToString());
        var snap = db.Snapshot();
        ReplaceAll("places", snap.Places.Select(p =>
            (p.Guid.ToString(), Record("place", p.Guid.ToString(), p))));
        ReplaceAll("place_tombstones", snap.Tombstones.Select(t =>
            (t.Guid.ToString(), Record("placeTombstone", t.Guid.ToString(), t))));
        SetMeta("placeOverlay", JsonSerializer.Serialize(new
        {
            snap.LocalNames, snap.LocalJurisdictions, snap.LocalRefs,
        }, Json));
        LogImport("place database", "places", snap.Places.Count);
    }

    public PlaceDatabase LoadPlaces()
    {
        var places = All("places").Select(Read<Place>).ToList();
        var tombstones = All("place_tombstones")
            .Select(Read<PlaceTombstone>).ToList();
        var overlay = GetMeta("placeOverlay") is { } raw
            ? JsonNode.Parse(raw)!.AsObject() : new JsonObject();
        var db = new PlaceDatabase();
        db.Restore(new PlaceDatabaseSnapshot(
            places, tombstones,
            overlay["localNames"]?.Deserialize<Dictionary<Guid, List<PlaceName>>>(Json) ?? [],
            overlay["localJurisdictions"]?.Deserialize<Dictionary<Guid, List<JurisdictionPeriod>>>(Json) ?? [],
            overlay["localRefs"]?.Deserialize<Dictionary<Guid, List<ExternalPlaceRef>>>(Json) ?? []));
        return db;
    }

    // ---- person/event place links (person-card GUID) -----------------

    public void SavePersonPlaceLinks(IEnumerable<PersonPlaceLink> links)
        => SetMeta("personPlaceLinks",
            JsonSerializer.Serialize(links.ToList(), Json));

    public IReadOnlyList<PersonPlaceLink> LoadPersonPlaceLinks()
        => GetMeta("personPlaceLinks") is { } raw
            ? JsonSerializer.Deserialize<List<PersonPlaceLink>>(raw, Json) ?? []
            : [];

    /// <summary>Assign/replace one person event's place GUID.</summary>
    public PersonPlaceLink AssignEventPlace(string personId, string role, Guid placeGuid)
    {
        var links = LoadPersonPlaceLinks()
            .Where(l => !(l.PersonId == personId
                && l.Role.Equals(role, StringComparison.OrdinalIgnoreCase)))
            .Append(new PersonPlaceLink(personId, placeGuid, role)).ToList();
        SavePersonPlaceLinks(links);
        return links[^1];
    }

    // ---- workbench ----------------------------------------------------

    public void SaveWorkbench(AssertionWorkbench wb)
    {
        ReplaceAll("assertions", wb.Assertions.Select(a =>
            (a.Id.ToString(), Record("assertion", a.Id.ToString(), a))));
        ReplaceAll("negative_evidence", wb.Negative.Select(n =>
            (n.Id.ToString(), Record("negativeEvidence", n.Id.ToString(), n))));
        ReplaceAll("dna_alignments", wb.Dna.Select((d, i) =>
            ($"{d.PersonId}|{d.Predicate}|{d.HypothesisValue}",
             Record("dnaAlignment",
                 $"{d.PersonId}|{d.Predicate}|{d.HypothesisValue}", d))));
        LogImport("workbench", "workbench",
            wb.Assertions.Count + wb.Negative.Count + wb.Dna.Count);
    }

    public AssertionWorkbench LoadWorkbench()
    {
        var wb = new AssertionWorkbench();
        foreach (var a in All("assertions").Select(Read<Assertion>)) wb.Add(a);
        foreach (var n in All("negative_evidence").Select(Read<NegativeEvidence>)) wb.Add(n);
        foreach (var d in All("dna_alignments").Select(Read<DnaAlignment>)) wb.Add(d);
        return wb;
    }

    // ---- DNA observations (never raw DNA) -----------------------------

    public void SaveDnaObservations(
        IEnumerable<SegmentObservation> segments,
        IEnumerable<GedmatchMatchRow> matches)
    {
        var segs = segments.ToList();
        var rows = matches.ToList();
        ReplaceAll("segment_observations", segs.Select(s =>
            (s.Id.ToString(), Record("segmentObservation", s.Id.ToString(), s))));
        ReplaceAll("match_observations", rows.Select((m, i) =>
            ($"{m.KitNumber}|{i}", Record("matchObservation", $"{m.KitNumber}|{i}", m))));
        LogImport("dna observations", "dna", segs.Count + rows.Count);
    }

    public (IReadOnlyList<SegmentObservation> Segments,
            IReadOnlyList<GedmatchMatchRow> Matches) LoadDnaObservations()
        => (All("segment_observations").Select(Read<SegmentObservation>).ToList(),
            All("match_observations").Select(Read<GedmatchMatchRow>).ToList());

    // ---- Ancestry multi-kit observations ------------------------------

    /// <summary>Persist Ancestry kits + dated match/shared-match
    /// observations (owner/manager/permission meta included).
    /// Observations only, never raw DNA.</summary>
    public void SaveAncestryObservations(AncestryObservationSnapshot snapshot)
    {
        ReplaceAll("dna_kits", snapshot.Kits.Select(k =>
            (k.KitId.ToString(), Record("dnaKit", k.KitId.ToString(), k))));
        ReplaceAll("ancestry_match_observations", snapshot.Matches.Select(m =>
        {
            var id = PairId(m.KitAId, m.KitBId);
            return (id, Record("ancestryMatchObservation", id, m));
        }));
        ReplaceAll("shared_match_observations", snapshot.SharedMatches.Select(m =>
        {
            var id = PairId(m.KitAId, m.KitBId);
            return (id, Record("sharedMatchObservation", id, m));
        }));
        LogImport("ancestry multi-kit", "ancestry-dna",
            snapshot.Kits.Count + snapshot.Matches.Count
            + snapshot.SharedMatches.Count);
    }

    public AncestryObservationSnapshot LoadAncestryObservations() => new(
        All("dna_kits").Select(Read<AncestryKitRecord>).ToList(),
        All("ancestry_match_observations")
            .Select(Read<AncestryMatchRecord>).ToList(),
        All("shared_match_observations")
            .Select(Read<AncestrySharedMatchRecord>).ToList());

    // ---- manual people + kit access -----------------------------------

    public void SaveManualPeople(
        IEnumerable<ManualPersonRecord> people,
        IEnumerable<KitAccessRecord> access)
    {
        var peopleList = people.ToList();
        var accessList = access.ToList();
        ReplaceAll("manual_people", peopleList.Select(p =>
            (p.PersonId.ToString(),
                Record("manualPerson", p.PersonId.ToString(), p))));
        ReplaceAll("kit_access", accessList.Select(a =>
        {
            var id = $"{a.AccessorPersonId:D}|{a.KitId:D}";
            return (id, Record("kitAccess", id, a));
        }));
        LogImport("manual entry", "manual-people",
            peopleList.Count + accessList.Count);
    }

    public (IReadOnlyList<ManualPersonRecord> People,
        IReadOnlyList<KitAccessRecord> Access) LoadManualPeople() => (
        All("manual_people").Select(Read<ManualPersonRecord>).ToList(),
        All("kit_access").Select(Read<KitAccessRecord>).ToList());

    private static string PairId(Guid a, Guid b) =>
        a.CompareTo(b) < 0 ? $"{a:D}|{b:D}" : $"{b:D}|{a:D}";

    // ---- FREX JSONL canonical export / import -------------------------

    /// <summary>Canonical FREX JSONL: header + one record per line.
    /// This file alone restores the store; SQLite is not required to
    /// read it (database independence).</summary>
    public string ExportJsonl()
    {
        var sb = new StringBuilder();
        sb.AppendLine(JsonSerializer.Serialize(new
        {
            frex = "0.2.1",
            profile = "full",
            exportedAt = DateTimeOffset.UtcNow,
            schemaVersion = SchemaVersion,
            rawDna = "never carried",
        }));
        foreach (var table in Tables)
            foreach (var record in All(table))
                sb.AppendLine(record.ToJsonString());
        var tree = GetMeta("tree");
        if (tree is not null)
            sb.AppendLine(new JsonObject
            {
                ["type"] = "treeMeta",
                ["id"] = "tree",
                ["meta"] = JsonNode.Parse(tree),
            }.ToJsonString());
        var overlay = GetMeta("placeOverlay");
        if (overlay is not null)
            sb.AppendLine(new JsonObject
            {
                ["type"] = "placeOverlay",
                ["id"] = "overlay",
                ["meta"] = JsonNode.Parse(overlay),
            }.ToJsonString());
        return sb.ToString();
    }

    /// <summary>Import FREX JSONL records. Unknown record types are
    /// reported, never guessed; raw-DNA keys are rejected outright.</summary>
    public FrexImportReport ImportJsonl(string jsonl, string source = "frex-jsonl")
    {
        var warnings = new List<string>();
        var counts = new Dictionary<string, int>();
        var total = 0;
        using var tx = _db.BeginTransaction();
        var lineNo = 0;
        foreach (var line in jsonl.Split('\n',
                     StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            lineNo++;
            JsonObject record;
            try { record = JsonNode.Parse(line)!.AsObject(); }
            catch (JsonException)
            {
                warnings.Add($"Line {lineNo}: not valid JSON, skipped.");
                continue;
            }
            if (record.ContainsKey("frex")) continue; // header
            var type = record["type"]?.GetValue<string>();
            if (type is null)
            {
                warnings.Add($"Line {lineNo}: no record type, skipped.");
                continue;
            }
            if (HasRawDnaKey(record))
            {
                warnings.Add($"Line {lineNo}: raw DNA payload rejected — FREX carries observations only.");
                continue;
            }
            if (type is "treeMeta" or "placeOverlay")
            {
                var key = type == "treeMeta" ? "tree" : "placeOverlay";
                using var cmd = _db.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = """
                    INSERT INTO meta (key, value) VALUES ($k, $v)
                    ON CONFLICT(key) DO UPDATE SET value=$v;
                    """;
                cmd.Parameters.AddWithValue("$k", key);
                cmd.Parameters.AddWithValue("$v", record["meta"]!.ToJsonString());
                cmd.ExecuteNonQuery();
                continue;
            }
            if (!TypeToTable.TryGetValue(type, out var table))
            {
                warnings.Add($"Line {lineNo}: unknown record type '{type}', skipped (preserved nowhere, not guessed).");
                continue;
            }
            var id = record["id"]?.GetValue<string>()
                     ?? Guid.NewGuid().ToString();
            Put(table, id, record, tx);
            counts[type] = counts.GetValueOrDefault(type) + 1;
            total++;
        }
        tx.Commit();
        LogImport(source, "frex-jsonl", total);
        return new FrexImportReport(total, counts, warnings);
    }

    private static readonly string[] RawKeys =
        ["rsid", "allele", "allele1", "allele2", "genotype", "genotypes",
         "vcf", "bam", "rawdata", "snpArray", "calls"];

    private static bool HasRawDnaKey(JsonNode node) => node switch
    {
        JsonObject obj => obj.Any(kv =>
            RawKeys.Contains(kv.Key, StringComparer.OrdinalIgnoreCase)
            || (kv.Value is not null && HasRawDnaKey(kv.Value))),
        JsonArray arr => arr.Any(item => item is not null && HasRawDnaKey(item)),
        _ => false,
    };

    // ---- backup / status ----------------------------------------------

    /// <summary>Consistent SQLite backup copy (VACUUM INTO). The FREX
    /// JSONL export is the portable backup; this is the fast local one.</summary>
    public string Backup(string backupPath)
    {
        var full = System.IO.Path.GetFullPath(backupPath);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        if (File.Exists(full)) File.Delete(full);
        using var cmd = _db.CreateCommand();
        cmd.CommandText = "VACUUM INTO $path;";
        cmd.Parameters.AddWithValue("$path", full);
        cmd.ExecuteNonQuery();
        return full;
    }

    public FrexStoreStatus Status()
    {
        var counts = Tables.ToDictionary(t => t, t =>
            Convert.ToInt32(Scalar(_db, $"SELECT COUNT(*) FROM {t};")));
        var treeSource = GetMeta("tree") is { } raw
            ? JsonNode.Parse(raw)!["sourceName"]?.GetValue<string>() : null;
        var last = GetMeta("lastImportUtc") is { } s
            && DateTimeOffset.TryParse(s, out var dto) ? dto : (DateTimeOffset?)null;
        return new FrexStoreStatus(Path, SchemaVersion,
            File.Exists(Path) ? new FileInfo(Path).Length : 0,
            counts, treeSource, last);
    }

    // ---- plumbing -------------------------------------------------------

    private static void Exec(SqliteConnection db, string sql)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private static void Exec(SqliteConnection db, SqliteTransaction tx, string sql)
    {
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private static object? Scalar(SqliteConnection db, string sql)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = sql;
        return cmd.ExecuteScalar();
    }

    public void Dispose() => _db.Dispose();
}
