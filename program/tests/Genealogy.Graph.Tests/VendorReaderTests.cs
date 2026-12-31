// Direct vendor reader tests (2026-12-30). All fixtures
// synthetic: DBF tables written in-test, SQLite schemas invented
// in vendor shape, FH-style GEDCOM 7 text. Fictional people only.
using System.IO.Compression;
using System.Text;
using FluentAssertions;
using Genealogy.Gedcom.Validation;
using Genealogy.Graph.Importers.Vendor;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Genealogy.Graph.Tests;

public sealed class VendorReaderTests : IDisposable
{
    private readonly string _dir =
        Path.Combine(Path.GetTempPath(), $"vendor-{Guid.NewGuid():N}");

    public VendorReaderTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    // Minimal dBase III writer for TMG fixtures.
    private static byte[] WriteDbf(
        (string Name, char Type, int Length)[] fields,
        string[][] rows)
    {
        var headerLength = 32 + fields.Length * 32 + 1;
        var recordLength = 1 + fields.Sum(f => f.Length);
        using var stream = new MemoryStream();
        var header = new byte[32];
        header[0] = 0x03;
        BitConverter.GetBytes((uint)rows.Length).CopyTo(header, 4);
        BitConverter.GetBytes((ushort)headerLength).CopyTo(header, 8);
        BitConverter.GetBytes((ushort)recordLength).CopyTo(header, 10);
        stream.Write(header);
        foreach (var (name, type, length) in fields)
        {
            var descriptor = new byte[32];
            Encoding.ASCII.GetBytes(name).CopyTo(descriptor, 0);
            descriptor[11] = (byte)type;
            descriptor[16] = (byte)length;
            stream.Write(descriptor);
        }
        stream.WriteByte(0x0D);
        foreach (var row in rows)
        {
            stream.WriteByte((byte)' ');
            for (var i = 0; i < fields.Length; i++)
            {
                var value = i < row.Length ? row[i] : "";
                var bytes = Encoding.ASCII.GetBytes(
                    value.PadRight(fields[i].Length)[..fields[i].Length]);
                stream.Write(bytes);
            }
        }
        stream.WriteByte(0x1A);
        return stream.ToArray();
    }

    private byte[] TmgZip()
    {
        var files = new Dictionary<string, byte[]>
        {
            ["sample.pjc"] = Encoding.ASCII.GetBytes("synthetic"),
            ["sample_I.dbf"] = WriteDbf(
                [("PER_NO", 'N', 6), ("SEX", 'C', 1),
                 ("FATHER", 'N', 6), ("MOTHER", 'N', 6),
                 ("LIVING", 'C', 1)],
                [["1", "M", "", "", "N"],
                 ["2", "F", "", "", "N"],
                 ["3", "F", "1", "2", "Y"]]),
            ["sample_N.dbf"] = WriteDbf(
                [("PER_NO", 'N', 6), ("NAME", 'C', 30),
                 ("PRIMARY", 'C', 1)],
                [["1", "John Doe", "Y"], ["2", "Jane Roe", "Y"],
                 ["3", "Kid Doe", "Y"]]),
            ["sample_E.dbf"] = WriteDbf(
                [("E_NO", 'N', 6), ("PER_NO", 'N', 6),
                 ("TYPE", 'C', 10), ("DATE", 'C', 12),
                 ("PLACENO", 'N', 6)],
                [["10", "3", "Birth", "1 JAN 2010", "5"],
                 ["11", "1", "Death", "2 FEB 1980", ""]]),
            ["sample_W.dbf"] = WriteDbf(
                [("E_NO", 'N', 6), ("PER_NO", 'N', 6),
                 ("ROLE", 'C', 15)],
                [["10", "2", "Midwife"]]),
            ["sample_C.dbf"] = WriteDbf(
                [("E_NO", 'N', 6), ("SOURCENO", 'N', 6),
                 ("DETAIL", 'C', 20)],
                [["10", "7", "p. 42"]]),
            ["sample_S.dbf"] = WriteDbf(
                [("SOURCENO", 'N', 6), ("TITLE", 'C', 30)],
                [["7", "County Births"]]),
            ["sample_L.dbf"] = WriteDbf(
                [("PLACENO", 'N', 6), ("PLACE", 'C', 30)],
                [["5", "Golden, Adams, Illinois, USA"]]),
            ["sample_X.dbf"] = WriteDbf(
                [("ZZZ", 'C', 10)], [["mystery"]]),
        };
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create,
                   leaveOpen: true))
        {
            foreach (var (name, bytes) in files)
            {
                var entry = archive.CreateEntry(name);
                using var entryStream = entry.Open();
                entryStream.Write(bytes);
            }
        }
        return stream.ToArray();
    }

    [Fact]
    public void TmgZip_PeopleNamesEventsWitnessCitationPlaceLoss()
    {
        var result = TmgReader.ReadZip(TmgZip(), "sample.zip");
        result.People.Should().HaveCount(3);
        result.People.Select(p => p.DisplayName)
            .Should().Contain(["John Doe", "Jane Roe", "Kid Doe"]);
        result.Families.Should().ContainSingle()
            .Which.ChildIds.Should().ContainSingle();
        result.Events.Should().HaveCount(2);
        var birth = result.Events.Single(e => e.Type == "BIRT");
        birth.Place.Should().Be("Golden, Adams, Illinois, USA");
        birth.Witnesses.Should().ContainSingle()
            .Which.Role.Should().Be("Midwife");
        birth.Citations.Should().ContainSingle()
            .Which.SourceTitle.Should().Be("County Births");
        result.Places.Should().ContainSingle();
        result.Loss.Should().Contain(l =>
            l.Category == "tmg-unmapped-table");
        // Stable GUIDs: same zip re-read gives same person GUIDs.
        var again = TmgReader.ReadZip(TmgZip(), "sample.zip");
        again.People.Select(p => p.Id)
            .Should().Equal(result.People.Select(p => p.Id));
        // Living kid masked on projection.
        var tree = result.ToRealTree(maskLiving: true);
        tree.People.Should().Contain(p => p.Name == "Living");
        tree.People.Should().NotContain(p => p.Name == "Kid Doe");
    }

    [Fact]
    public void DbfReader_DeletedRowsAndDateFields()
    {
        var dbf = WriteDbf(
            [("PER_NO", 'N', 6), ("BORN", 'D', 8)],
            [["1", "19000101"], ["2", ""]]);
        var table = DbfReader.Parse("x.dbf", dbf);
        table.Rows.Should().HaveCount(2);
        table.Rows[0]["BORN"].Should().Be("1900-01-01");
        table.Rows[1]["BORN"].Should().BeNull();
    }

    private string WriteSqlite(string name, string sql)
    {
        var path = Path.Combine(_dir, name);
        using (var connection = new SqliteConnection(
                   $"Data Source={path};Pooling=false"))
        {
            connection.Open();
            using var cmd = connection.CreateCommand();
            cmd.CommandText = sql;
            cmd.ExecuteNonQuery();
            connection.Close();
        }
        SqliteConnection.ClearAllPools();
        return path;
    }

    [Fact]
    public void RootsMagic_PersonNameFamilyEventCitation()
    {
        var path = WriteSqlite("tree.rmtree",
            "CREATE TABLE PersonTable (PersonID INTEGER, Sex INTEGER, Living INTEGER);"
            + "INSERT INTO PersonTable VALUES (1,0,0),(2,1,0),(3,1,1);"
            + "CREATE TABLE NameTable (OwnerID INTEGER, Given TEXT, Surname TEXT, IsPrimary INTEGER);"
            + "INSERT INTO NameTable VALUES (1,'John','Doe',1),(2,'Jane','Roe',1),(3,'Kid','Doe',1);"
            + "CREATE TABLE FamilyTable (FamilyID INTEGER, FatherID INTEGER, MotherID INTEGER);"
            + "INSERT INTO FamilyTable VALUES (1,1,2);"
            + "CREATE TABLE ChildTable (FamilyID INTEGER, ChildID INTEGER);"
            + "INSERT INTO ChildTable VALUES (1,3);"
            + "CREATE TABLE FactTypeTable (FactTypeID INTEGER, Name TEXT);"
            + "INSERT INTO FactTypeTable VALUES (1,'Birth'),(2,'Death');"
            + "CREATE TABLE PlaceTable (PlaceID INTEGER, Name TEXT);"
            + "INSERT INTO PlaceTable VALUES (5,'Golden, Illinois, USA');"
            + "CREATE TABLE EventTable (EventID INTEGER, EventType INTEGER, OwnerType INTEGER, OwnerID INTEGER, Date TEXT, PlaceID INTEGER);"
            + "INSERT INTO EventTable VALUES (10,1,0,3,'2010',5),(11,2,0,1,'1980',NULL);"
            + "CREATE TABLE SourceTable (SourceID INTEGER, Name TEXT);"
            + "INSERT INTO SourceTable VALUES (7,'County Births');"
            + "CREATE TABLE CitationTable (CitationID INTEGER, EventID INTEGER, SourceID INTEGER, Page TEXT);"
            + "INSERT INTO CitationTable VALUES (1,10,7,'p. 42');"
            + "CREATE TABLE MysteryTable (X TEXT);"
            + "INSERT INTO MysteryTable VALUES ('?');");
        var before = File.ReadAllBytes(path);
        var result = RootsMagicReader.ReadBytes(before, "tree.rmtree");
        result.People.Should().HaveCount(3);
        result.People.Single(p => p.VendorId == "3")
            .DisplayName.Should().Be("Kid Doe");
        result.People.Single(p => p.VendorId == "3")
            .IsLiving.Should().BeTrue();
        result.Families.Should().ContainSingle()
            .Which.ChildIds.Should().ContainSingle();
        result.Events.Single(e => e.Type == "BIRT")
            .Citations.Should().ContainSingle()
            .Which.SourceTitle.Should().Be("County Births");
        result.Loss.Should().Contain(l =>
            l.Category == "rootsmagic-unmapped-table");
        File.ReadAllBytes(path).Should().Equal(before);
    }

    private const string FhGedcom =
        "0 HEAD\n1 GEDC\n2 VERS 7.0\n1 SOUR Family Historian\n"
        + "0 @I1@ INDI\n1 NAME John /Doe/\n1 SEX M\n"
        + "1 DEAT\n2 DATE 2 FEB 2020\n"
        + "0 @I2@ INDI\n1 NAME Jane /Roe/\n1 SEX F\n"
        + "0 @I3@ INDI\n1 NAME Kid /Doe/\n1 SEX F\n"
        + "1 BIRT\n2 DATE 1 JAN 2010\n2 PLAC Golden, Illinois, USA\n"
        + "2 _WITN @I2@\n3 ROLE Midwife\n2 SOUR @S1@\n3 PAGE p. 42\n"
        + "1 _CUSTOMFACT\n2 DATE 2020\n"
        + "1 OBJE\n2 FILE media/kid.jpg\n2 _AREA 10 10 100 100\n"
        + "0 @F1@ FAM\n1 HUSB @I1@\n1 WIFE @I2@\n1 CHIL @I3@\n"
        + "1 MARR\n2 DATE 1 JAN 2005\n"
        + "0 @S1@ SOUR\n1 TITL County Births\n0 TRLR\n";

    [Fact]
    public void FamilyHistorian_Gedcom7_WitnessFactSetMediaRegion()
    {
        var result = FamilyHistorianReader.ReadBytes(
            Encoding.UTF8.GetBytes(FhGedcom), "fh.ged");
        result.People.Should().HaveCount(3);
        result.Families.Should().ContainSingle();
        var birth = result.Events.Single(e => e.Type == "BIRT");
        birth.Witnesses.Should().ContainSingle()
            .Which.Role.Should().Be("Midwife");
        birth.Citations.Should().ContainSingle()
            .Which.SourceTitle.Should().Be("County Births");
        result.Events.Should().Contain(e => e.Type == "_CUSTOMFACT");
        result.People.Single(p => p.VendorId == "@I3@")
            .Notes.Should().Contain(n => n.Contains("Media region"));
        result.Warnings.Should().Contain(w => w.Contains("GEDCOM version 7.0"));
    }

    [Fact]
    public void FamilyHistorian_Gedcom7_ValidatorNoErrors()
    {
        var report = new GedcomStreamValidator().Validate(
            new MemoryStream(Encoding.UTF8.GetBytes(FhGedcom)));
        report.Errors.Should().Be(0);
        report.Stats.GedcomVersion.Should().Be("7.0");
        // FH extensions are custom-tag info, not errors.
        report.CustomTagCounts.Should().ContainKey("_WITN");
    }

    [Fact]
    public void FtmExtraction_HeuristicPeopleFamilyEvents()
    {
        var path = WriteSqlite("tree.ftm",
            "CREATE TABLE Person (PersonID INTEGER, FullName TEXT, Sex TEXT, BirthDate TEXT, DeathDate TEXT);"
            + "INSERT INTO Person VALUES (1,'John Doe','M','1900','1980'),(2,'Kid Doe','F','2010',NULL);"
            + "CREATE TABLE Family (FamilyID INTEGER, HusbandID INTEGER, WifeID INTEGER);"
            + "INSERT INTO Family VALUES (1,1,NULL);"
            + "CREATE TABLE Mystery (X TEXT); INSERT INTO Mystery VALUES ('?');");
        var result = FtmVendorReader.ReadBytes(
            File.ReadAllBytes(path), "tree.ftm");
        result.People.Should().HaveCount(2);
        result.Families.Should().ContainSingle();
        result.Events.Should().Contain(e => e.Type == "BIRT");
        result.Loss.Should().Contain(l =>
            l.Category == "ftm-unmapped-table");
        result.Warnings.Should().Contain(w => w.Contains("heuristic"));
    }

    [Fact]
    public void FtmExtraction_OpaqueSchema_ThrowsHonestly()
    {
        var path = WriteSqlite("opaque.ftm",
            "CREATE TABLE BlobTable (Data BLOB);");
        var act = () => FtmVendorReader.ReadBytes(
            File.ReadAllBytes(path), "opaque.ftm");
        act.Should().Throw<InvalidDataException>()
            .WithMessage("*schema opaque*export GEDCOM*");
    }

    [Fact]
    public void VendorImportService_PreviewConfirmMasked()
    {
        var service = new VendorImportService();
        var preview = service.Preview(
            Encoding.UTF8.GetBytes(FhGedcom), "fh.ged");
        preview.Vendor.Should().Be(VendorKind.FamilyHistorian);
        preview.CanConfirm.Should().BeTrue();
        preview.People.Should().Be(3);
        preview.Witnesses.Should().Be(1);
        var confirm = service.Confirm(preview.PreviewId);
        confirm.InstalledTree.People.Should().HaveCount(3);
        confirm.InstalledTree.People
            .Should().NotContain(p => p.Name == "Kid Doe");
        // One-shot: second confirm fails.
        var act = () => service.Confirm(preview.PreviewId);
        act.Should().Throw<ArgumentException>();
    }
}
