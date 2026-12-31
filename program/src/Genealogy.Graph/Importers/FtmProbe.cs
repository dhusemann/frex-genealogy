// Family Tree Maker file support (2026-12-30, Project author: protected
// zip "like ftm", then "Add protected zip + FTM file support").
//
// Honest scope:
// - .ftmb backup: a zip container. We inventory it (tree file,
//   media, any embedded GEDCOM, encryption) and can probe the
//   embedded .ftm. If it embeds a .ged, the normal GEDCOM routes
//   read it (GedcomContainer), password included.
// - .ftm tree file: modern FTM stores it as SQLite. We open it
//   READ-ONLY + immutable, list tables/columns/row counts, and
//   give heuristic person/family counts from table names only.
//   No person names or facts are read, so nothing living can leak.
//   The FTM schema is proprietary and versioned; this is a probe
//   report, NOT a full import, and is never claimed as one.
//   For a real import, export GEDCOM from FTM (already handled).
// - We never write to an .ftm/.ftmb file. Embedded files are
//   extracted to delete-on-close temp files only.
using Genealogy.Gedcom.Parsing;
using Microsoft.Data.Sqlite;

namespace Genealogy.Graph.Importers;

public enum FtmFileKind
{
    /// <summary>.ftmb zip backup container.</summary>
    Backup,
    /// <summary>.ftm tree file (SQLite in modern FTM).</summary>
    Tree,
    /// <summary>Neither extension nor recognised magic.</summary>
    Unknown,
}

public sealed record FtmTableInfo(
    string Name, string Kind, IReadOnlyList<string> Columns, long? RowCount);

public sealed record FtmProbeReport(
    string FileName,
    FtmFileKind Kind,
    long FileSizeBytes,
    bool IsZipContainer,
    bool IsEncrypted,
    string EncryptionSummary,
    IReadOnlyList<ContainerEntryInfo> Entries,
    string? EmbeddedTreeEntry,
    string? EmbeddedGedcomEntry,
    int MediaEntryCount,
    long MediaBytes,
    bool IsSqlite,
    string? SqliteNote,
    IReadOnlyList<FtmTableInfo> Tables,
    long? HeuristicPersonCount,
    long? HeuristicFamilyCount,
    IReadOnlyList<string> Notes)
{
    /// <summary>Always false today: probe only, no schema import.</summary>
    public bool FullImportSupported => false;
}

public static class FtmProbe
{
    private static readonly string[] MediaExtensions =
    [
        ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".tif", ".tiff",
        ".webp", ".mp3", ".wav", ".mp4", ".mov", ".pdf", ".doc",
        ".docx", ".txt", ".rtf",
    ];

    public static FtmFileKind KindOf(string fileName)
    {
        var ext = Path.GetExtension(fileName);
        if (ext.Equals(".ftmb", StringComparison.OrdinalIgnoreCase))
            return FtmFileKind.Backup;
        if (ext.Equals(".ftm", StringComparison.OrdinalIgnoreCase))
            return FtmFileKind.Tree;
        return FtmFileKind.Unknown;
    }

    public static bool IsFtmFileName(string fileName) =>
        KindOf(fileName) != FtmFileKind.Unknown;

    /// <summary>Probe a file on disk. Never writes to it.</summary>
    public static FtmProbeReport ProbeFile(
        string path, ZipPassword? password = null)
    {
        var bytes = File.ReadAllBytes(path);
        return ProbeBytes(bytes, Path.GetFileName(path), password);
    }

    /// <summary>Probe uploaded bytes (.ftmb inventory + embedded
    /// .ftm probe, or a bare .ftm SQLite probe).</summary>
    public static FtmProbeReport ProbeBytes(
        byte[] content, string fileName, ZipPassword? password = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        fileName = Path.GetFileName(fileName);
        var kind = KindOf(fileName);
        var notes = new List<string>
        {
            "Probe only: the FTM schema is proprietary, so this "
            + "reports what is readable and does not import people. "
            + "Export GEDCOM from Family Tree Maker for a full import.",
            "No person names or facts were read; nothing living "
            + "can appear in this report.",
        };
        var info = ProtectedZip.InspectBytes(content);
        if (info is not null)
        {
            if (kind == FtmFileKind.Unknown) kind = FtmFileKind.Backup;
            var tree = info.Entries.FirstOrDefault(e =>
                e.Extension == ".ftm" && !e.IsDirectory);
            var gedcom = info.Entries.FirstOrDefault(e =>
                e.Extension is ".ged" or ".gedcom");
            var media = info.Entries.Where(e =>
                MediaExtensions.Contains(e.Extension)).ToArray();
            var tables = new List<FtmTableInfo>();
            var isSqlite = false;
            string? sqliteNote = null;
            long? people = null, families = null;
            if (gedcom is not null)
                notes.Add($"Embedded GEDCOM entry '{gedcom.Name}' can be "
                    + "imported/validated through the GEDCOM routes.");
            if (tree is not null)
            {
                try
                {
                    var treeBytes = ExtractEntry(content, tree, password);
                    var probe = ProbeSqlite(treeBytes, notes);
                    isSqlite = probe.IsSqlite;
                    sqliteNote = probe.Note;
                    tables = probe.Tables;
                    people = probe.People;
                    families = probe.Families;
                }
                catch (EncryptedZipException ex)
                {
                    sqliteNote = ex.Message;
                    notes.Add("Embedded tree could not be probed: "
                        + ex.Message);
                }
            }
            else
            {
                notes.Add("No embedded .ftm tree entry found.");
            }
            return new FtmProbeReport(
                fileName, kind, content.Length, IsZipContainer: true,
                info.IsEncrypted, info.EncryptionSummary, info.Entries,
                tree?.Name, gedcom?.Name, media.Length,
                media.Sum(m => Math.Max(0, m.Size)),
                isSqlite, sqliteNote, tables, people, families, notes);
        }

        // Bare .ftm (or unknown): SQLite probe on the bytes.
        if (kind == FtmFileKind.Unknown) kind = FtmFileKind.Tree;
        var sqlite = ProbeSqlite(content, notes);
        return new FtmProbeReport(
            fileName, kind, content.Length, IsZipContainer: false,
            IsEncrypted: false, "not a zip container", [],
            EmbeddedTreeEntry: null, EmbeddedGedcomEntry: null,
            MediaEntryCount: 0, MediaBytes: 0,
            sqlite.IsSqlite, sqlite.Note, sqlite.Tables,
            sqlite.People, sqlite.Families, notes);
    }

    private static byte[] ExtractEntry(
        byte[] content, ContainerEntryInfo entry, ZipPassword? password)
    {
        using var stream = new MemoryStream(content);
        if (entry.IsEncrypted)
            return ProtectedZip.DecryptEntryToBytes(
                stream, entry.Name, password);
        using var archive = new System.IO.Compression.ZipArchive(
            stream, System.IO.Compression.ZipArchiveMode.Read);
        var source = archive.GetEntry(entry.Name)
            ?? throw new InvalidDataException(
                $"Entry '{entry.Name}' vanished from container.");
        using var input = source.Open();
        using var output = new MemoryStream();
        input.CopyTo(output);
        return output.ToArray();
    }

    private sealed record SqliteProbe(
        bool IsSqlite, string? Note, List<FtmTableInfo> Tables,
        long? People, long? Families);

    private static SqliteProbe ProbeSqlite(byte[] content, List<string> notes)
    {
        const string magic = "SQLite format 3";
        var isSqlite = content.Length >= 16
            && System.Text.Encoding.ASCII.GetString(content, 0, 15) == magic;
        if (!isSqlite)
        {
            return new SqliteProbe(false,
                "Not a plain SQLite database (no 'SQLite format 3' "
                + "header). Older/encrypted FTM files and SQLCipher "
                + "databases look like this; contents are not readable "
                + "without FTM itself.",
                [], null, null);
        }
        var temp = Path.Combine(Path.GetTempPath(),
            $"genealogy-ftm-probe-{Guid.NewGuid():N}.ftm");
        try
        {
            File.WriteAllBytes(temp, content);
            // Read-only + immutable: SQLite cannot create -wal/-shm
            // sidecars or checkpoint anything into the copy, and the
            // original file is never opened at all. Pooling off so
            // no handle lingers past the probe.
            var uri = new Uri(temp).AbsoluteUri + "?mode=ro&immutable=1";
            using var connection = new SqliteConnection(
                $"Data Source={uri};Pooling=false");
            connection.Open();
            var tables = new List<FtmTableInfo>();
            var names = new List<(string Name, string Kind)>();
            using (var cmd = connection.CreateCommand())
            {
                cmd.CommandText =
                    "SELECT name, type FROM sqlite_master "
                    + "WHERE type IN ('table','view') "
                    + "AND name NOT LIKE 'sqlite_%' ORDER BY name";
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                    names.Add((reader.GetString(0), reader.GetString(1)));
            }
            foreach (var (name, tableKind) in names)
            {
                var columns = new List<string>();
                using (var cmd = connection.CreateCommand())
                {
                    cmd.CommandText =
                        $"PRAGMA table_info({QuoteLiteral(name)})";
                    using var reader = cmd.ExecuteReader();
                    while (reader.Read()) columns.Add(reader.GetString(1));
                }
                long? rows = null;
                try
                {
                    using var cmd = connection.CreateCommand();
                    cmd.CommandText =
                        $"SELECT COUNT(*) FROM {QuoteIdentifier(name)}";
                    rows = Convert.ToInt64(cmd.ExecuteScalar(),
                        System.Globalization.CultureInfo.InvariantCulture);
                }
                catch (SqliteException)
                {
                    rows = null; // view over missing table etc.
                }
                tables.Add(new FtmTableInfo(name, tableKind, columns, rows));
            }
            connection.Close();
            SqliteConnection.ClearAllPools();

            long? Heuristic(params string[] exact)
            {
                var match = tables.FirstOrDefault(t =>
                    exact.Contains(t.Name,
                        StringComparer.OrdinalIgnoreCase));
                return match?.RowCount;
            }
            var people = Heuristic("Person", "People", "Individual",
                "Individuals", "tblPerson");
            var families = Heuristic("Family", "Families", "tblFamily");
            if (people is not null || families is not null)
                notes.Add("Person/family counts are heuristic, from "
                    + "table names only; the FTM schema is not "
                    + "interpreted, so treat them as approximate.");
            else
                notes.Add("No Person/Family-named table found, so no "
                    + "heuristic counts; schema is opaque to us.");
            return new SqliteProbe(true,
                "Plain SQLite, opened read-only/immutable on a temp "
                + "copy; original untouched.",
                tables, people, families);
        }
        catch (SqliteException ex)
        {
            return new SqliteProbe(true,
                $"SQLite header present but database could not be read "
                + $"read-only ({ex.Message}). It may be encrypted "
                + "(SQLCipher) or corrupt.",
                [], null, null);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { if (File.Exists(temp)) File.Delete(temp); }
            catch (IOException) { /* temp copy; best effort */ }
            catch (UnauthorizedAccessException) { /* best effort */ }
        }
    }

    private static string QuoteIdentifier(string name) =>
        "\"" + name.Replace("\"", "\"\"") + "\"";

    private static string QuoteLiteral(string value) =>
        "'" + value.Replace("'", "''") + "'";
}
