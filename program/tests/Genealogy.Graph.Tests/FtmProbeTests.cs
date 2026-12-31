// FTM .ftmb/.ftm probe tests (2026-12-30). Synthetic SQLite
// "FTM-like" file and zip backup, fictional schema names only;
// probe must stay read-only and never claim a full import.
using System.IO.Compression;
using FluentAssertions;
using Genealogy.Gedcom.Parsing;
using Genealogy.Graph.Importers;
using ICSharpCode.SharpZipLib.Zip;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Genealogy.Graph.Tests;

public sealed class FtmProbeTests : IDisposable
{
    private readonly string _dir =
        Path.Combine(Path.GetTempPath(), $"ftm-probe-{Guid.NewGuid():N}");

    public FtmProbeTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private string WriteSyntheticFtm(string name = "tree.ftm")
    {
        var path = Path.Combine(_dir, name);
        using (var connection = new SqliteConnection(
                   $"Data Source={path};Pooling=false"))
        {
            connection.Open();
            using var cmd = connection.CreateCommand();
            cmd.CommandText =
                "CREATE TABLE Person (PersonID INTEGER, FullName TEXT);"
                + "INSERT INTO Person VALUES (1,'Jane Doe'),(2,'John Doe');"
                + "CREATE TABLE Family (FamilyID INTEGER);"
                + "INSERT INTO Family VALUES (1);"
                + "CREATE TABLE Mystery (X TEXT);";
            cmd.ExecuteNonQuery();
            connection.Close();
        }
        SqliteConnection.ClearAllPools();
        return path;
    }

    [Fact]
    public void BareFtm_SqliteProbe_TablesAndHeuristics_NoNames()
    {
        var path = WriteSyntheticFtm();
        var before = File.ReadAllBytes(path);
        var probe = FtmProbe.ProbeFile(path);
        probe.Kind.Should().Be(FtmFileKind.Tree);
        probe.IsSqlite.Should().BeTrue();
        probe.FullImportSupported.Should().BeFalse();
        probe.Tables.Select(t => t.Name)
            .Should().Contain(["Person", "Family", "Mystery"]);
        probe.HeuristicPersonCount.Should().Be(2);
        probe.HeuristicFamilyCount.Should().Be(1);
        // No person names anywhere in the report surface.
        string.Join(" ", probe.Notes).Should().NotContain("Jane");
        probe.Tables.SelectMany(t => t.Columns)
            .Should().NotContain("Jane Doe");
        // Original untouched, no sidecar files created.
        File.ReadAllBytes(path).Should().Equal(before);
        Directory.GetFiles(_dir).Should().ContainSingle();
    }

    [Fact]
    public void Ftmb_Inventory_MediaTreeAndEmbeddedProbe()
    {
        var ftmPath = WriteSyntheticFtm();
        var backup = Path.Combine(_dir, "backup.ftmb");
        using (var file = File.Create(backup))
        using (var archive = new ZipArchive(file, ZipArchiveMode.Create))
        {
            archive.CreateEntryFromFile(ftmPath, "tree.ftm");
            var media = archive.CreateEntry("media/pic.jpg");
            using var s = media.Open();
            s.Write([9, 8, 7], 0, 3);
        }
        var probe = FtmProbe.ProbeFile(backup);
        probe.Kind.Should().Be(FtmFileKind.Backup);
        probe.IsZipContainer.Should().BeTrue();
        probe.EmbeddedTreeEntry.Should().Be("tree.ftm");
        probe.EmbeddedGedcomEntry.Should().BeNull();
        probe.MediaEntryCount.Should().Be(1);
        probe.IsSqlite.Should().BeTrue();
        probe.HeuristicPersonCount.Should().Be(2);
    }

    [Fact]
    public void Ftmb_Protected_NeedsPassword_ThenProbes()
    {
        var ftmPath = WriteSyntheticFtm();
        var backup = Path.Combine(_dir, "protected.ftmb");
        using (var file = File.Create(backup))
        using (var zip = new ZipOutputStream(file) { Password = "pw-test" })
        {
            var entry = new ZipEntry("tree.ftm") { AESKeySize = 256 };
            zip.PutNextEntry(entry);
            var bytes = File.ReadAllBytes(ftmPath);
            zip.Write(bytes, 0, bytes.Length);
            zip.CloseEntry();
            zip.Finish();
        }
        var noPassword = FtmProbe.ProbeFile(backup);
        noPassword.IsEncrypted.Should().BeTrue();
        noPassword.SqliteNote.Should().Contain("password is required");
        using var password = ZipPassword.FromString("pw-test");
        var probe = FtmProbe.ProbeFile(backup, password);
        probe.IsSqlite.Should().BeTrue();
        probe.HeuristicPersonCount.Should().Be(2);
    }

    [Fact]
    public void NonSqliteFtm_ReportedHonestly()
    {
        var path = Path.Combine(_dir, "old.ftm");
        File.WriteAllBytes(path, [0xD0, 0xCF, 0x11, 0xE0, 1, 2, 3]);
        var probe = FtmProbe.ProbeFile(path);
        probe.IsSqlite.Should().BeFalse();
        probe.SqliteNote.Should().Contain("Not a plain SQLite");
        probe.Tables.Should().BeEmpty();
    }

    [Fact]
    public void GedcomImport_BareFtm_PreviewCarriesProbe_CannotConfirm()
    {
        var path = WriteSyntheticFtm();
        var service = new GedcomImportService();
        var preview = service.Preview(
            File.ReadAllBytes(path), "tree.ftm",
            new GedcomImportOptions(Source: GedcomSource.FamilyTreeMaker));
        preview.CanConfirm.Should().BeFalse();
        preview.FtmProbe.Should().NotBeNull();
        preview.FtmProbe!.HeuristicPersonCount.Should().Be(2);
        preview.Errors.Should().Contain(e => e.Contains("Bare .ftm"));
    }
}
