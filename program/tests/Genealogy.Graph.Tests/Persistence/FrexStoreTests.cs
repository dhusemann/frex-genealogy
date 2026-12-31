using FluentAssertions;
using Genealogy.Dna.Gedmatch;
using Genealogy.Dna.KitManagement;
using Genealogy.Graph.Importers;
using Genealogy.Graph.Persistence;
using Genealogy.Graph.Places;
using Genealogy.Graph.Workbench;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Genealogy.Graph.Tests.Persistence;

public sealed class FrexStoreTests : IDisposable
{
    private readonly string _dir =
        Path.Combine(Path.GetTempPath(), $"frex-store-{Guid.NewGuid():N}");
    private string DbPath => Path.Combine(_dir, "frex.db");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private static RealTreeLoadResult SampleTree() => new(
        "synthetic.ged", true,
        [new RealTreePerson("@I1@", "Ada Synthetic", "F", "1900", "Example, Sample, USA",
            "1980", false, [new RealTreeEvent("BIRT", "1900", "Example, Sample, USA", null)],
            ["note"], [Guid.Parse("11111111-1111-4111-8111-111111111111")],
            new WorkedPersonStatus("Ada Synthetic", PictureStatus.Unknown,
                WorkedRole.Unknown, [], [], false, null), ["@I1@"])],
        [new RealTreeFamily("@F1@", null, "@I1@", [], [])],
        [], new ImportProvenance("GEDCOM", "synthetic.ged"));

    [Fact]
    public void ImportSurvivesRestart()
    {
        using (var store = FrexStore.Open(DbPath))
        {
            store.SaveTree(SampleTree());
            var places = new PlaceDatabase();
            var local = places.AddLocal("Synthetic Cemetery", PlaceKind.Cemetery,
                "Sample", "Example", "USA", source: "field visit");
            var reference = places.ImportReference("GeoNames",
                [new Place(Guid.Empty, "Example Town", PlaceKind.Town,
                    PlaceLayer.Reference,
                    ExternalRefs: [new ExternalPlaceRef(ExternalPlaceSystem.GeoNames, "123")],
                    Source: "GeoNames")]);
            reference.Added.Should().Be(1);
            var town = places.ByExternalRef(ExternalPlaceSystem.GeoNames, "123")!;
            places.AddLocalName(town.Guid,
                new PlaceName("Old Example", 1850, 1900, Source: "deed"));
            store.SavePlaces(places);

            var wb = new AssertionWorkbench();
            wb.Add(Assertion.New("@I1@", AssertionPredicate.BirthDate, "1900",
                "county record", "tester", EvidenceKind.PrimaryRecord, 0.9));
            wb.Add(NegativeEvidence.New("@I1@", AssertionPredicate.BirthDate, "1901",
                "birth register", "county archive", new DateOnly(2026, 12, 31),
                "entry if born 1901", 0.8, "tester"));
            store.SaveWorkbench(wb);

            store.SaveDnaObservations(
                [new SegmentObservation(Guid.NewGuid(),
                    GedmatchKitId.FromKitNumber("AB1234567"),
                    GedmatchKitId.FromKitNumber("CD7654321"),
                    "AB1234567", "CD7654321", "1", 1000, 500000, 12.5, 900)],
                [new GedmatchMatchRow(GedmatchKitId.FromKitNumber("AB1234567"),
                    "AB1234567", "synthetic", 42.0, 12.5, 3, 4.0)]);
            _ = local;
        }
        SqliteConnection.ClearAllPools();

        using var reopened = FrexStore.Open(DbPath);
        var tree = reopened.LoadTree();
        tree.Should().NotBeNull();
        tree!.People.Should().ContainSingle(p => p.Name == "Ada Synthetic");
        tree.Families.Should().ContainSingle();
        var places2 = reopened.LoadPlaces();
        places2.LocalCount.Should().Be(1);
        places2.Search("Old Example").Should().ContainSingle(
            "local historical name overlay survives restart");
        places2.Search("Synthetic Cemetery").Should().ContainSingle();
        var wb2 = reopened.LoadWorkbench();
        wb2.Assertions.Should().ContainSingle();
        wb2.Negative.Should().ContainSingle();
        wb2.Card("@I1@", "Ada Synthetic").Birth!.Value.Should().Be("1900");
        var (segments, matches) = reopened.LoadDnaObservations();
        segments.Should().ContainSingle(s => s.Build == GenomeBuild.GRCh37);
        matches.Should().ContainSingle(m => m.TotalCentimorgans == 42.0);
        reopened.Status().SchemaVersion.Should().Be(FrexStore.CurrentSchemaVersion);
    }

    [Fact]
    public void FrexJsonlExportRestoresFreshStore()
    {
        string jsonl;
        using (var store = FrexStore.Open(DbPath))
        {
            store.SaveTree(SampleTree());
            jsonl = store.ExportJsonl();
        }
        jsonl.Should().Contain("\"frex\"").And.Contain("\"type\":\"person\"");
        SqliteConnection.ClearAllPools();

        var fresh = Path.Combine(_dir, "fresh.db");
        using var restored = FrexStore.Open(fresh);
        var report = restored.ImportJsonl(jsonl);
        report.Records.Should().Be(2);
        report.Warnings.Should().BeEmpty();
        restored.LoadTree()!.People.Should().ContainSingle();
    }

    [Fact]
    public void ImportRejectsRawDnaAndUnknownTypes()
    {
        using var store = FrexStore.Open(DbPath);
        var report = store.ImportJsonl(string.Join('\n',
            """{"frex":"0.2.1","profile":"full"}""",
            """{"type":"segmentObservation","id":"x","genotype":"AA"}""",
            """{"type":"mystery","id":"y"}""",
            "not json"));
        report.Records.Should().Be(0);
        report.Warnings.Should().HaveCount(3);
    }

    [Fact]
    public void BackupOpensWithSameCounts()
    {
        string backup;
        using (var store = FrexStore.Open(DbPath))
        {
            store.SaveTree(SampleTree());
            backup = store.Backup(Path.Combine(_dir, "backup.db"));
        }
        SqliteConnection.ClearAllPools();
        using var copy = FrexStore.Open(backup);
        copy.LoadTree()!.People.Should().ContainSingle();
    }

    [Fact]
    public void MigrationFromV1AndNewerSchemaRefused()
    {
        Directory.CreateDirectory(_dir);
        using (var db = new SqliteConnection($"Data Source={DbPath}"))
        {
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = """
                CREATE TABLE people (id TEXT PRIMARY KEY, frex_json TEXT NOT NULL, updated_utc TEXT NOT NULL);
                CREATE TABLE families (id TEXT PRIMARY KEY, frex_json TEXT NOT NULL, updated_utc TEXT NOT NULL);
                CREATE TABLE assertions (id TEXT PRIMARY KEY, frex_json TEXT NOT NULL, updated_utc TEXT NOT NULL);
                CREATE TABLE negative_evidence (id TEXT PRIMARY KEY, frex_json TEXT NOT NULL, updated_utc TEXT NOT NULL);
                CREATE TABLE dna_alignments (id TEXT PRIMARY KEY, frex_json TEXT NOT NULL, updated_utc TEXT NOT NULL);
                CREATE TABLE places (id TEXT PRIMARY KEY, frex_json TEXT NOT NULL, updated_utc TEXT NOT NULL);
                CREATE TABLE place_tombstones (id TEXT PRIMARY KEY, frex_json TEXT NOT NULL, updated_utc TEXT NOT NULL);
                CREATE TABLE segment_observations (id TEXT PRIMARY KEY, frex_json TEXT NOT NULL, updated_utc TEXT NOT NULL);
                CREATE TABLE match_observations (id TEXT PRIMARY KEY, frex_json TEXT NOT NULL, updated_utc TEXT NOT NULL);
                CREATE TABLE meta (key TEXT PRIMARY KEY, value TEXT NOT NULL);
                PRAGMA user_version=1;
                """;
            cmd.ExecuteNonQuery();
        }
        SqliteConnection.ClearAllPools();
        using (var store = FrexStore.Open(DbPath))
            store.SchemaVersion.Should().Be(FrexStore.CurrentSchemaVersion);
        SqliteConnection.ClearAllPools();

        using (var db = new SqliteConnection($"Data Source={DbPath}"))
        {
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = "PRAGMA user_version=99;";
            cmd.ExecuteNonQuery();
        }
        SqliteConnection.ClearAllPools();
        Action open = () => FrexStore.Open(DbPath);
        open.Should().Throw<InvalidDataException>()
            .WithMessage("*newer than supported*");
    }
}
