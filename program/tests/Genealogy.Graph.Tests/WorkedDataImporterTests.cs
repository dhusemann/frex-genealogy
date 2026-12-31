using FluentAssertions;
using Genealogy.Dna.KitManagement;
using Genealogy.Graph.Cypher;
using Genealogy.Graph.Importers;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Genealogy.Graph.Tests;

public class WorkedDataImporterTests
{
    private static readonly Guid Home =
        Guid.Parse("11111111-2222-3333-4444-555555555555");

    [Fact]
    public void AncestryMatchCsvProvenanceUnknownRawKept()
    {
        var csv = "Match Name,Shared cM,Shared Segments,GUID,Estimated Relationship,Match Side,Unweighted cM,Future Col\n" +
                  "Match A,229,12,AAAAAAAA-AAAA-AAAA-AAAA-AAAAAAAAAAAA,2nd cousin,Paternal side,240,raw-keep\n" +
                  "No Guid,50,3,not-a-guid,4th cousin,,55,x\n";
        var result = CsvImporters.ImportAncestryMatches(csv, "matches.csv", Home);
        result.Records.Should().HaveCount(2);
        result.Records[0].Value.SharedCentimorgans.Should().Be(229);
        result.Records[0].Provenance.SourceFormat.Should().Be("ancestry-match-csv");
        result.Records[0].UnknownFields.Should().Contain("Future Col");
        result.Records[0].RawFields["Future Col"].Should().Be("raw-keep");
        result.Records[1].Warnings.Should().NotBeEmpty();
        result.Observations!.Matches.Should().ContainSingle();
    }

    [Fact]
    public void ThruLinesCsvPathHypotheticalHomeFromUrl()
    {
        var csv = "Match Name,DNA Relationship,Tree Relationship,Shared cM,Shared Segments,GUID,URL,Family Line,Confidence,Meioses,Path,Ancestor\n" +
                  "Match A,2nd cousin,2nd cousin,229,12,AAAAAAAA-AAAA-AAAA-AAAA-AAAAAAAAAAAA," +
                  $"https://www.ancestry.com/dna/tests/{Home}/match/AAAAAAAA-AAAA-AAAA-AAAA-AAAAAAAAAAAA," +
                  "Ancestor Family Line,99.5,6,Ancestor > Connector > Match A,Ancestor\n";
        var result = CsvImporters.ImportThruLines(csv, "thrulines.csv");
        var row = result.Records.Single().Value;
        row.HomeKitId.Should().Be(Home);
        row.Hypothetical.Should().BeTrue();
        row.ProposedPath.Should().Equal("Ancestor", "Connector", "Match A");
        result.Observations!.Matches.Should().ContainSingle();
    }

    [Fact]
    public void MatchNoteParsingCmSegmentsMrcaPathGuid()
    {
        var note = MatchNoteParser.Parse(
            "Eleanor 66 cM / 5 segments, longest segment 22 cM. " +
            "MRCA: Synthetic Ancestor & Synthetic Spouse. " +
            "Path: Synthetic Match > Synthetic Parent > Synthetic Ancestor. " +
            "GUID 11111111-2222-3333-4444-555555555555. Half 1st cousin.");
        note.SharedCentimorgans.Should().Be(66);
        note.SegmentCount.Should().Be(5);
        note.LongestSegmentCentimorgans.Should().Be(22);
        note.MrcaCouple.Should().Contain("Synthetic Ancestor");
        note.PathNames.Should().HaveCount(3);
        note.KitGuid.Should().NotBeNull();
        // Nothing invented when absent.
        var empty = MatchNoteParser.Parse("checked shared matches, nothing yet");
        empty.SharedCentimorgans.Should().BeNull();
        empty.MrcaCouple.Should().BeNull();
    }

    [Fact]
    public void TagsPictureBlackBlueOrangeRoles()
    {
        TagsPictureInterpreter.Interpret("A", ["DNA Match"],
            "connection-dna-match-black-bg.png").Picture.Should().Be(PictureStatus.Black);
        TagsPictureInterpreter.Interpret("B", ["DNA Match"],
            "connection-unplaced-blue-bg.png").Picture.Should().Be(PictureStatus.Blue);
        TagsPictureInterpreter.Interpret("C", ["DNA Match"],
            "connection-abnormal-orange-bg.png").Picture.Should().Be(PictureStatus.Orange);
        TagsPictureInterpreter.Interpret("D", ["Connector", "DNA Match"], null)
            .Role.Should().Be(WorkedRole.ConnectorAndMatch);
    }

    [Fact]
    public void GedcomWorkedDataMarkersNotesPicture()
    {
        var path = WriteTempGedcom();
        try
        {
            var result = GedcomWorkedDataInterpreter.InterpretFile(path);
            var match = result.Records.Select(r => r.Value)
                .Single(p => p.Name.Contains("Match"));
            match.DnaMarkerGuids.Should().ContainSingle();
            match.Notes.Single().SharedCentimorgans.Should().Be(66);
            match.Status.Picture.Should().Be(PictureStatus.Black);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void RealTreeLoadMaskLivingSearchGraph()
    {
        var path = WriteTempGedcom();
        try
        {
            var tree = RealTreeLoader.LoadFile(path,
                new RealTreeOptions(MaskLiving: true), isSample: true);
            tree.IsSample.Should().BeTrue();
            tree.People.Should().HaveCount(3);
            tree.Families.Should().ContainSingle();
            tree.DnaMarkerCount.Should().Be(1);
            tree.People.Should().Contain(p => p.Name == "Living" && p.BirthDate == null);
            var (page, total) = RealTreeLoader.SearchPeople(tree, "Match");
            total.Should().Be(1);
            page.Should().ContainSingle();
            var graph = new CypherGraph().AddToGraph(tree);
            new CypherExecutor(graph).Execute(
                "MATCH (p:Person)-[:PARENT_OF]->(c:Person) RETURN c.name AS child")
                .Rows.Should().NotBeEmpty();
        }
        finally { File.Delete(path); }
        var act = () => RealTreeLoader.LoadFile(
            Path.Combine(Path.GetTempPath(), "no-such-tree.ged"));
        act.Should().Throw<FileNotFoundException>()
            .WithMessage("*no real tree loaded*");
    }

    [Fact]
    public void PythonSqliteImporterKnownUnknownTables()
    {
        var path = Path.Combine(Path.GetTempPath(),
            $"dna-python-{Guid.NewGuid():N}.db");
        try
        {
            using (var connection = new SqliteConnection(
                $"Data Source={path};Pooling=False"))
            {
                connection.Open();
                void Exec(string sql)
                {
                    using var cmd = connection.CreateCommand();
                    cmd.CommandText = sql;
                    cmd.ExecuteNonQuery();
                }
                Exec("CREATE TABLE services(service_id INTEGER PRIMARY KEY, code TEXT, name TEXT)");
                Exec("INSERT INTO services VALUES(1,'ancestry','AncestryDNA')");
                Exec("CREATE TABLE tester_kits(kit_id INTEGER PRIMARY KEY, person_id INTEGER, service_id INTEGER, service_kit_id TEXT, tester_label TEXT)");
                Exec($"INSERT INTO tester_kits VALUES(1,1,1,'{Home}','Home Kit')");
                Exec("INSERT INTO tester_kits VALUES(2,2,1,'hexnotguid','23andMe-ish')");
                Exec("CREATE TABLE profiles(profile_id INTEGER PRIMARY KEY, person_id INTEGER, service_id INTEGER, service_profile_id TEXT, display_name TEXT)");
                Exec("INSERT INTO profiles VALUES(1,3,1,'AAAAAAAA-AAAA-AAAA-AAAA-AAAAAAAAAAAA','Match A')");
                Exec("CREATE TABLE match_observations(observation_id INTEGER PRIMARY KEY, kit_id INTEGER, profile_id INTEGER, shared_cm REAL, segment_count INTEGER, longest_segment_cm REAL)");
                Exec("INSERT INTO match_observations VALUES(1,1,1,229,12,41)");
                Exec("CREATE TABLE mystery_table(id INTEGER, payload TEXT)");
                Exec("INSERT INTO mystery_table VALUES(1,'keep raw')");
            }
            var result = PythonSqliteImporter.Import(path);
            result.UnknownTables.Should().Contain("mystery_table");
            result.Tables["mystery_table"].Single()["payload"].Should().Be("keep raw");
            result.Observations.Matches.Should().ContainSingle()
                .Which.SharedCentimorgans.Should().Be(229);
            result.Warnings.Should().Contain(w => w.Contains("not a GUID"));
        }
        finally
        {
            // Windows: pooled SQLite handles can keep the temp file
            // locked after dispose. Clear pools, then retry briefly.
            SqliteConnection.ClearAllPools();
            for (var attempt = 0; ; attempt++)
            {
                try { File.Delete(path); break; }
                catch (IOException) when (attempt < 10)
                {
                    Thread.Sleep(100);
                }
            }
        }
    }

    [Fact]
    public void PythonInboxClassificationUnknownQuarantined()
    {
        PythonInboxImporter.Classify("x.csv",
            ["Match Name", "Ancestor", "Path", "Family Line"])
            .Should().Be(InboxFileKind.ThruLines);
        PythonInboxImporter.Classify("x.csv", ["Match Name", "Shared cM", "GUID"])
            .Should().Be(InboxFileKind.AncestryMatches);
        PythonInboxImporter.Classify("x.csv", ["Match GUID", "Shared Percentage"])
            .Should().Be(InboxFileKind.TwentyThreeAndMeMatches);
        PythonInboxImporter.Classify("x.csv", ["whatever", "columns"])
            .Should().Be(InboxFileKind.Unknown);
    }

    private static string WriteTempGedcom()
    {
        var path = Path.Combine(Path.GetTempPath(),
            $"worked-{Guid.NewGuid():N}.ged");
        File.WriteAllText(path, """
            0 HEAD
            1 SOUR SyntheticWorkedSample
            1 GEDC
            2 VERS 5.5.1
            0 @I1@ INDI
            1 NAME Synthetic /Ancestor/
            1 BIRT
            2 DATE 1 JAN 1900
            1 DEAT
            2 DATE 1 JAN 1970
            0 @I2@ INDI
            1 NAME Synthetic /Match/
            1 BIRT
            2 DATE 1 JAN 1955
            1 DEAT
            2 DATE 1 JAN 2020
            1 EVEN
            2 TYPE DNA Markers
            2 DESC AAAAAAAA-AAAA-AAAA-AAAA-AAAAAAAAAAAA
            1 NOTE Eleanor 66 cM / 5 segments. MRCA: Synthetic Ancestor & Spouse
            1 OBJE
            2 FILE connection-dna-match-black-bg.png
            1 _TAG DNA Match
            0 @I3@ INDI
            1 NAME Living /Person/
            1 BIRT
            2 DATE 1 JAN 1990
            0 @F1@ FAM
            1 HUSB @I1@
            1 CHIL @I2@
            1 CHIL @I3@
            0 TRLR
            """);
        return path;
    }
}

public class TreeMergeStreamingTests
{
    private static string WriteGed(string body)
    {
        var path = Path.Combine(Path.GetTempPath(), $"tree-{Guid.NewGuid():N}.ged");
        File.WriteAllText(path, body);
        return path;
    }

    [Fact]
    public void StreamingLoadReportsProgress()
    {
        var path = WriteGed("""
            0 HEAD
            1 GEDC
            2 VERS 5.5.1
            0 @I1@ INDI
            1 NAME A /One/
            1 _UID UID-ONE
            0 @I2@ INDI
            1 NAME B /Two/
            0 @F1@ FAM
            1 HUSB @I1@
            1 CHIL @I2@
            0 TRLR
            """);
        try
        {
            var progress = new List<TreeLoadProgress>();
            var tree = RealTreeLoader.LoadFileStreaming(path,
                progress: progress.Add, progressEveryRecords: 1);
            tree.People.Should().HaveCount(2);
            tree.People[0].IdentityKeys.Should().Contain("_UID:UID-ONE");
            progress.Should().NotBeEmpty();
            progress.Last().Fraction.Should().Be(1);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void SubsetOverlayMergesByUidNotName()
    {
        var fullPath = WriteGed("""
            0 HEAD
            1 GEDC
            2 VERS 5.5.1
            0 @I1@ INDI
            1 NAME Same /Name/
            1 _UID UID-ONE
            1 BIRT
            2 DATE 1 JAN 1900
            0 @I2@ INDI
            1 NAME Other /Person/
            0 TRLR
            """);
        var subsetPath = WriteGed("""
            0 HEAD
            1 GEDC
            2 VERS 5.5.1
            0 @I9@ INDI
            1 NAME Same /Name/
            1 _UID UID-ONE
            1 DEAT
            2 DATE 1 JAN 1970
            1 NOTE overlay note
            0 @I10@ INDI
            1 NAME Same /Name/
            1 BIRT
            2 DATE 1 JAN 1901
            0 TRLR
            """);
        try
        {
            var full = RealTreeLoader.LoadFileStreaming(fullPath);
            var subset = RealTreeLoader.LoadFileStreaming(subsetPath);
            var (merged, report) = TreeMerger.Overlay(full, subset);
            report.MatchedPeople.Should().Be(1);   // UID match
            report.AddedPeople.Should().Be(1);     // same name, no ID: NOT merged
            merged.People.Should().HaveCount(3);
            merged.People.Single(p => p.XrefId == "@I1@")
                .DeathDate.Should().Be("1 JAN 1970");
            merged.People.Single(p => p.XrefId == "@I1@")
                .Notes.Should().Contain("overlay note");
        }
        finally { File.Delete(fullPath); File.Delete(subsetPath); }
    }
}
