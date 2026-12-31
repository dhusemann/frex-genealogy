using FluentAssertions;
using Genealogy.Gedcom.Editing;
using Genealogy.Gedcom.Validation;
using Xunit;

namespace Genealogy.Gedcom.Tests.Editing;

public sealed class GedcomFixerTests : IDisposable
{
    private readonly string _dir =
        Path.Combine(Path.GetTempPath(), $"gedcom-fix-{Guid.NewGuid():N}");

    public GedcomFixerTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private (string In, string Out) Paths(string gedcom)
    {
        var input = Path.Combine(_dir, "in.ged");
        File.WriteAllText(input, gedcom);
        return (input, Path.Combine(_dir, "out.ged"));
    }

    private const string Head =
        "0 HEAD\n1 SOUR Test\n1 GEDC\n2 VERS 5.5.1\n1 CHAR UTF-8\n";

    [Fact]
    public void Never_Overwrites_Original()
    {
        var (input, _) = Paths(Head + "0 TRLR\n");
        var act = () => new GedcomFixer().FixFile(input, input);
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void DryRun_Writes_Nothing_But_Counts()
    {
        var (input, output) = Paths(Head + "0 @I1@ INDI   \n");
        var report = new GedcomFixer().FixFile(
            input, output, dryRun: true);
        File.Exists(output).Should().BeFalse();
        report.CountOf("FIX-ADD-TRLR").Should().Be(1);
        report.CountOf("FIX-TRAILING-SPACE").Should().Be(1);
    }

    [Fact]
    public void Fixes_Trlr_TrailingSpace_Blank_LevelJump_Date()
    {
        var (input, output) = Paths(Head
            + "0 @I1@ INDI   \n\n3 NAME John /Smith/\n"
            + "1 BIRT\n2 DATE 1967-12-05\n");
        var report = new GedcomFixer().FixFile(input, output);
        var text = File.ReadAllText(output);
        text.Should().Contain("1 NAME John /Smith/");
        text.Should().Contain("2 DATE 5 DEC 1967");
        text.TrimEnd().Should().EndWith("0 TRLR");
        report.CountOf("FIX-LEVEL-JUMP").Should().Be(1);
        report.CountOf("FIX-DATE-FORMAT").Should().Be(1);
        report.CountOf("FIX-BLANK-LINE").Should().Be(1);
        // Original untouched.
        File.ReadAllText(input).Should().Contain("1967-12-05");
    }

    [Fact]
    public void Splits_Long_Lines_With_Conc()
    {
        var (input, output) = Paths(Head
            + "0 @I1@ INDI\n1 NOTE " + new string('x', 600) + "\n0 TRLR\n");
        var report = new GedcomFixer().FixFile(input, output);
        report.CountOf("FIX-SPLIT-LONG-LINE").Should().Be(1);
        File.ReadAllLines(output).Should()
            .OnlyContain(l => l.Length <= 255);
        File.ReadAllText(output).Should().Contain("2 CONC ");
    }

    [Fact]
    public void Removes_Only_Identical_Duplicate_Records()
    {
        var (input, output) = Paths(Head
            + "0 @I1@ INDI\n1 NAME John /Smith/\n"
            + "0 @I1@ INDI\n1 NAME John /Smith/\n"
            + "0 @I2@ INDI\n1 NAME Mary /Jones/\n"
            + "0 @I2@ INDI\n1 NAME Mary /Brown/\n0 TRLR\n");
        var report = new GedcomFixer().FixFile(input, output);
        report.CountOf("FIX-DUPLICATE-RECORD").Should().Be(1);
        report.CountOf("FIX-DUPLICATE-RECORD-KEPT").Should().Be(1);
        var text = File.ReadAllText(output);
        text.Split("@I1@").Length.Should().Be(2); // one definition left
        text.Should().Contain("Mary /Brown/");    // differing kept
    }

    [Fact]
    public void StripTag_Removes_Subtree_Only_When_Asked()
    {
        var gedcom = Head
            + "0 @I1@ INDI\n1 NAME John /Smith/\n"
            + "2 SOUR @S1@\n3 _APID 123\n3 PAGE p1\n0 @S1@ SOUR\n0 TRLR\n";
        var (input, output) = Paths(gedcom);
        new GedcomFixer().FixFile(input, output);
        File.ReadAllText(output).Should().Contain("_APID");

        var report = new GedcomFixer().FixFile(input, output,
            new GedcomFixOptions
            {
                StripTags = new HashSet<string> { "_APID" },
            });
        report.CountOf("FIX-STRIP-TAG").Should().Be(1);
        var text = File.ReadAllText(output);
        text.Should().NotContain("_APID");
        text.Should().Contain("PAGE p1");
    }

    [Fact]
    public void Reciprocity_Adds_Missing_BackLinks()
    {
        var (input, output) = Paths(Head
            + "0 @I1@ INDI\n1 NAME Dad /Smith/\n"
            + "0 @I2@ INDI\n1 NAME Kid /Smith/\n1 FAMC @F1@\n"
            + "0 @F1@ FAM\n1 HUSB @I1@\n0 TRLR\n");
        var report = new GedcomFixer().FixFile(input, output);
        // FAMS for dad + CHIL for kid.
        report.CountOf("FIX-RECIPROCITY").Should().Be(2);
        var text = File.ReadAllText(output);
        text.Should().Contain("1 FAMS @F1@");
        text.Should().Contain("1 CHIL @I2@");

        var after = new GedcomStreamValidator().ValidateFile(output);
        after.RuleCountOf("PTR-RECIPROCITY").Should().Be(0);
    }

    [Fact]
    public void Revalidation_Improves_After_Fixes()
    {
        var (input, output) = Paths(Head
            + "0 @I1@ INDI\n3 NAME John /Smith/\n"
            + "1 NOTE " + new string('y', 400) + "\n");
        var before = new GedcomStreamValidator().ValidateFile(input);
        new GedcomFixer().FixFile(input, output);
        var after = new GedcomStreamValidator().ValidateFile(output);
        after.TotalIssues.Should().BeLessThan(before.TotalIssues);
        after.HasErrors.Should().BeFalse();
    }

    [Fact]
    public void Toggles_Disable_Fixes()
    {
        var (input, output) = Paths(Head
            + "0 @I1@ INDI\n1 BIRT\n2 DATE 1967-12-05\n0 TRLR\n");
        var report = new GedcomFixer().FixFile(input, output,
            new GedcomFixOptions { NormalizeDates = false });
        report.CountOf("FIX-DATE-FORMAT").Should().Be(0);
        File.ReadAllText(output).Should().Contain("1967-12-05");
    }
}
