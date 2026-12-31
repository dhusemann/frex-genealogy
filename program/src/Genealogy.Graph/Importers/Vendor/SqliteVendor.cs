// Read-only SQLite access for vendor files (RootsMagic .rmtree,
// FTM .ftm). The vendor file itself is never opened writable:
// bytes are copied to a temp file and opened mode=ro&immutable=1
// with pooling off, so no -wal/-shm sidecars and no lingering
// handles. Schema is inspected (tables/columns) before any query;
// missing tables/columns become loss entries, not guesses.
using Microsoft.Data.Sqlite;

namespace Genealogy.Graph.Importers.Vendor;

public sealed class SqliteVendorDb : IDisposable
{
    private readonly string _temp;
    private readonly SqliteConnection _connection;

    private SqliteVendorDb(string temp, SqliteConnection connection,
        IReadOnlyDictionary<string, IReadOnlyList<string>> schema)
    {
        _temp = temp;
        _connection = connection;
        Schema = schema;
    }

    /// <summary>Table/view name -> column names.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> Schema { get; }

    public static bool LooksSqlite(byte[] content) =>
        content.Length >= 16
        && System.Text.Encoding.ASCII.GetString(content, 0, 15)
            == "SQLite format 3";

    public static SqliteVendorDb Open(byte[] content, string label)
    {
        if (!LooksSqlite(content))
            throw new InvalidDataException(
                $"{label} is not a plain SQLite database "
                + "(no 'SQLite format 3' header); it may be encrypted "
                + "or an older proprietary format.");
        var temp = Path.Combine(Path.GetTempPath(),
            $"genealogy-vendor-{Guid.NewGuid():N}.db");
        File.WriteAllBytes(temp, content);
        try
        {
            var uri = new Uri(temp).AbsoluteUri + "?mode=ro&immutable=1";
            var connection = new SqliteConnection(
                $"Data Source={uri};Pooling=false");
            connection.Open();
            var schema = new Dictionary<string, IReadOnlyList<string>>(
                StringComparer.OrdinalIgnoreCase);
            var names = new List<string>();
            using (var cmd = connection.CreateCommand())
            {
                cmd.CommandText =
                    "SELECT name FROM sqlite_master WHERE type IN "
                    + "('table','view') AND name NOT LIKE 'sqlite_%' "
                    + "ORDER BY name";
                using var reader = cmd.ExecuteReader();
                while (reader.Read()) names.Add(reader.GetString(0));
            }
            foreach (var name in names)
            {
                var columns = new List<string>();
                using var cmd = connection.CreateCommand();
                cmd.CommandText = "PRAGMA table_info('"
                    + name.Replace("'", "''") + "')";
                using var reader = cmd.ExecuteReader();
                while (reader.Read()) columns.Add(reader.GetString(1));
                schema[name] = columns;
            }
            return new SqliteVendorDb(temp, connection, schema);
        }
        catch
        {
            SqliteConnection.ClearAllPools();
            try { if (File.Exists(temp)) File.Delete(temp); }
            catch (IOException) { /* best effort */ }
            catch (UnauthorizedAccessException) { /* best effort */ }
            throw;
        }
    }

    public bool HasTable(string name) => Schema.ContainsKey(name);

    public string? TableNamed(params string[] candidates) =>
        candidates.FirstOrDefault(Schema.ContainsKey);

    /// <summary>All rows of a table as alias-pickable dictionaries.
    /// Values stringified invariantly; blobs become a size note.</summary>
    public List<IReadOnlyDictionary<string, string?>> Rows(string table)
    {
        var rows = new List<IReadOnlyDictionary<string, string?>>();
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "SELECT * FROM \""
            + table.Replace("\"", "\"\"") + "\"";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var row = new Dictionary<string, string?>(
                StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < reader.FieldCount; i++)
            {
                row[reader.GetName(i)] = reader.IsDBNull(i) ? null
                    : reader.GetValue(i) switch
                    {
                        byte[] blob => $"<blob {blob.Length} bytes>",
                        var value => Convert.ToString(value,
                            System.Globalization.CultureInfo.InvariantCulture),
                    };
            }
            rows.Add(row);
        }
        return rows;
    }

    public void Dispose()
    {
        _connection.Close();
        _connection.Dispose();
        SqliteConnection.ClearAllPools();
        try { if (File.Exists(_temp)) File.Delete(_temp); }
        catch (IOException) { /* temp copy; best effort */ }
        catch (UnauthorizedAccessException) { /* best effort */ }
    }
}
