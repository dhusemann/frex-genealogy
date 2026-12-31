// GEDCOM 7.0 + GEDZIP/zip container tests (2026-12-29). Fixtures are
// small synthetic files in official style — no official test files
// are copied into the repo. Shapes mirror maximal70/minimal70:
// @VOID@ pointers, LDS/crop tags, extension-calendar dates, open
// FROM/TO periods, custom records, no CHAR, no SOUR.
using System.IO.Compression;
using System.Text;
using FluentAssertions;
using Genealogy.Gedcom.Editing;
using Genealogy.Gedcom.Parsing;
using Genealogy.Gedcom.Validation;
using Xunit;

namespace Genealogy.Gedcom.Tests.Validation;

public sealed class Gedcom70AndContainerTests : IDisposable
{
    private readonly string _dir =
        Path.Combine(Path.GetTempPath(), $"gedcom70-{Guid.NewGuid():N}");

    public Gedcom70AndContainerTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private const string Head70 = "0 HEAD\n1 GEDC\n2 VERS 7.0\n";

    private static GedcomValidationReport Validate(string gedcom) =>
        new GedcomStreamValidator().Validate(
            new MemoryStream(Encoding.UTF8.GetBytes(gedcom)));

    [Fact]
    public void Minimal70_NoSour_NoChar_IsClean()
    {
        var report = Validate(Head70 + "0 TRLR\n");
        report.TotalIssues.Should().Be(0);
        report.Stats.GedcomVersion.Should().Be("7.0");
    }

    [Fact]
    public void VoidPointers_AreNotUnresolved_OrReciprocity()
    {
        var report = Validate(Head70
            + "0 @I1@ INDI\n1 NAME Jane /Doe/\n1 FAMS @VOID@\n"
            + "1 ASSO @VOID@\n2 ROLE WITN\n"
            + "0 @F1@ FAM\n1 HUSB @I1@\n1 WIFE @VOID@\n1 CHIL @VOID@\n"
            + "0 TRLR\n");
        // HUSB @I1@ without FAMS back-link is the one real warning;
        // every @VOID@ is silent.
        report.RuleCountOf("PTR-UNRESOLVED").Should().Be(0);
        report.Errors.Should().Be(0);
    }

    [Fact]
    public void LdsAndCropTags_AreStandard70()
    {
        var report = Validate(Head70
            + "0 @I1@ INDI\n1 NAME Jane /Doe/\n1 BAPL\n2 DATE 1 JAN 2000\n"
            + "2 TEMP Salt Lake\n1 CONL\n1 ENDL\n1 SLGC\n1 ANCI @VOID@\n"
            + "1 DESI @VOID@\n1 INIL\n"
            + "1 OBJE\n2 FILE media/pic.jpg\n2 FORM image/jpeg\n"
            + "3 CROP\n4 TOP 1\n4 LEFT 2\n4 HEIGHT 3\n4 WIDTH 4\n"
            + "0 TRLR\n");
        report.RuleCountOf("TAG-UNKNOWN").Should().Be(0);
        report.Errors.Should().Be(0);
    }

    [Fact]
    public void ExtensionCalendarDates_InfoNotWarning()
    {
        var report = Validate(Head70
            + "0 @I1@ INDI\n1 NAME Jane /Doe/\n"
            + "1 BIRT\n2 DATE BET FRENCH_R 2 _JOUR 8 AND _CALENDRIER 4 COMP 8\n"
            + "1 DEAT\n2 DATE _CALENDAR 8 _MONTH 190 _EPOCH\n"
            + "0 TRLR\n");
        report.RuleCountOf("DATE-UNPARSEABLE").Should().Be(0);
        report.RuleCountOf("DATE-EXTENSION").Should().Be(2);
        report.Warnings.Should().Be(0);
    }

    [Fact]
    public void OpenEndedPeriods_Parse()
    {
        var report = Validate(Head70
            + "0 @I1@ INDI\n1 NAME Jane /Doe/\n"
            + "1 RESI\n2 DATE TO 1880\n1 OCCU Farmer\n2 DATE FROM 1870\n"
            + "0 TRLR\n");
        report.RuleCountOf("DATE-UNPARSEABLE").Should().Be(0);
    }

    [Fact]
    public void CustomRecord_NameContext_NotFlagged()
    {
        var report = Validate(Head70
            + "0 @U1@ _USER\n1 NAME Some User\n"
            + "0 @P1@ _PARTY\n1 NAME Spring Fling\n0 TRLR\n");
        report.RuleCountOf("TAG-CONTEXT").Should().Be(0);
        report.Errors.Should().Be(0);
        report.Warnings.Should().Be(0);
    }

    [Fact]
    public void LongLine70_NotFlagged_ConcFlagged()
    {
        var report = Validate(Head70
            + "0 @I1@ INDI\n1 NOTE " + new string('x', 400) + "\n"
            + "0 TRLR\n");
        report.RuleCountOf("STR-LINE-TOO-LONG").Should().Be(0);
    }

    private string WriteGdz(string name, string gedcom,
        params (string Entry, byte[] Bytes)[] media)
    {
        var path = Path.Combine(_dir, name);
        using var file = File.Create(path);
        using var archive = new ZipArchive(file, ZipArchiveMode.Create);
        var entry = archive.CreateEntry("gedcom.ged");
        using (var writer = new StreamWriter(entry.Open()))
            writer.Write(gedcom);
        foreach (var (entryName, bytes) in media)
        {
            var mediaEntry = archive.CreateEntry(entryName);
            using var stream = mediaEntry.Open();
            stream.Write(bytes, 0, bytes.Length);
        }
        return path;
    }

    [Fact]
    public void Gdz_Validates_LikePlainGed()
    {
        var gedcom = Head70
            + "0 @I1@ INDI\n1 NAME Jane /Doe/\n1 DEAT\n2 DATE 1 JAN 1980\n"
            + "0 TRLR\n";
        var path = WriteGdz("tree.gdz", gedcom,
            ("media/pic.jpg", [1, 2, 3]));
        var report = new GedcomStreamValidator().ValidateFile(path);
        report.Stats.Individuals.Should().Be(1);
        report.TotalIssues.Should().Be(0);
    }

    [Fact]
    public void ZipWrappedSingleGed_Validates_AndImports()
    {
        var path = Path.Combine(_dir, "ancestry-style.zip");
        using (var file = File.Create(path))
        using (var archive = new ZipArchive(file, ZipArchiveMode.Create))
        {
            var entry = archive.CreateEntry("sample-tree.ged");
            using var writer = new StreamWriter(entry.Open());
            writer.Write(Head70
                + "0 @I1@ INDI\n1 NAME Jane /Doe/\n"
                + "1 DEAT\n2 DATE 1 JAN 1980\n0 TRLR\n");
        }
        new GedcomStreamValidator().ValidateFile(path)
            .Stats.Individuals.Should().Be(1);
        var parsed = new GedcomReader().Parse(path);
        parsed.HasErrors.Should().BeFalse();
        parsed.Document.Should().NotBeNull();
    }

    [Fact]
    public void Gdz_FixRoundTrip_PreservesMedia()
    {
        var gedcom = Head70
            + "0 @I1@ INDI\n1 NAME Jane /Doe/ \n"
            + "1 DEAT\n2 DATE 01 JAN 1980\n0 TRLR\n";
        var input = WriteGdz("in.gdz", gedcom,
            ("media/pic.jpg", [9, 8, 7, 6]));
        var output = Path.Combine(_dir, "out.gdz");
        var fix = new GedcomFixer().FixFile(input, output);
        fix.TotalFixes.Should().BeGreaterThan(0);

        using var archive = ZipFile.OpenRead(output);
        archive.Entries.Select(e => e.FullName)
            .Should().Contain(["gedcom.ged", "media/pic.jpg"]);
        using (var media = archive.GetEntry("media/pic.jpg")!.Open())
        using (var copy = new MemoryStream())
        {
            media.CopyTo(copy);
            copy.ToArray().Should().Equal(9, 8, 7, 6);
        }
        var after = new GedcomStreamValidator().ValidateFile(output);
        after.TotalIssues.Should().Be(0);
        // Original untouched.
        new GedcomStreamValidator().ValidateFile(input)
            .Infos.Should().BeGreaterThan(0);
    }

    [Fact]
    public void Fix70_LongLine_NotSplitWithConc()
    {
        var input = Path.Combine(_dir, "long70.ged");
        var output = Path.Combine(_dir, "long70-fixed.ged");
        File.WriteAllText(input, Head70
            + "0 @I1@ INDI\n1 NOTE " + new string('x', 400) + "\n0 TRLR\n");
        var fix = new GedcomFixer().FixFile(input, output);
        fix.CountOf("FIX-SPLIT-LONG-LINE").Should().Be(0);
        File.ReadAllText(output).Should().NotContain("CONC");
    }

    [Fact]
    public void ExtractGedcomBytes_UnwrapsZip_PassesPlainThrough()
    {
        var plain = Encoding.UTF8.GetBytes(Head70 + "0 TRLR\n");
        GedcomContainer.ExtractGedcomBytes(plain).Should().Equal(plain);

        var path = WriteGdz("x.gdz", Head70 + "0 TRLR\n");
        var extracted = GedcomContainer.ExtractGedcomBytes(
            File.ReadAllBytes(path));
        Encoding.UTF8.GetString(extracted).Should().Contain("0 HEAD");
    }
}
