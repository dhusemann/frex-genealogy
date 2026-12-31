using System.Text;
using FluentAssertions;
using Genealogy.Gedcom.Validation;
using Xunit;

namespace Genealogy.Gedcom.Tests.Validation;

public sealed class GedcomStreamValidatorTests
{
    private static GedcomValidationReport Validate(
        string gedcom, GedcomValidationOptions? options = null) =>
        new GedcomStreamValidator().Validate(
            new MemoryStream(Encoding.UTF8.GetBytes(gedcom)), options);

    private const string Head =
        "0 HEAD\n1 SOUR Test\n1 GEDC\n2 VERS 5.5.1\n1 CHAR UTF-8\n";

    [Fact]
    public void Valid_File_Has_No_Errors()
    {
        var report = Validate(Head
            + "0 @I1@ INDI\n1 NAME John /Smith/\n1 BIRT\n2 DATE 1 JAN 1900\n"
            + "1 DEAT\n2 DATE 1 JAN 1980\n0 TRLR\n");
        report.HasErrors.Should().BeFalse();
        report.Stats.Individuals.Should().Be(1);
        report.Stats.GedcomVersion.Should().Be("5.5.1");
    }

    [Fact]
    public void Structure_Malformed_LevelJump_MissingTrlr_DuplicateXref()
    {
        var report = Validate(Head
            + "0 @I1@ INDI\n2 NAME Jumped /Level/\nnot a gedcom line\n"
            + "0 @I1@ INDI\n1 NAME Again /Smith/\n");
        report.RuleCountOf("STR-LEVEL-JUMP").Should().Be(1);
        report.RuleCountOf("STR-MALFORMED").Should().Be(1);
        report.RuleCountOf("STR-DUPLICATE-XREF").Should().Be(1);
        report.RuleCountOf("STR-MISSING-TRLR").Should().Be(1);
        report.HasErrors.Should().BeTrue();
    }

    [Fact]
    public void Structure_LongLine_And_ContConc()
    {
        var report = Validate(Head
            + "0 @I1@ INDI\n1 NOTE " + new string('x', 300) + "\n0 TRLR\n");
        report.RuleCountOf("STR-LINE-TOO-LONG").Should().Be(1);
    }

    [Fact]
    public void Tags_Unknown_And_Custom_Grouped()
    {
        var report = Validate(Head
            + "0 @I1@ INDI\n1 NAME John /Smith/\n1 FOOBAR x\n"
            + "1 _APID 123\n1 _APID 456\n0 TRLR\n");
        report.RuleCountOf("TAG-UNKNOWN").Should().Be(1);
        report.UnknownTagCounts["FOOBAR"].Should().Be(1);
        report.CustomTagCounts["_APID"].Should().Be(2);
        report.RuleCountOf("TAG-CUSTOM").Should().Be(2);
    }

    [Fact]
    public void Tags_Context_HusbOutsideFamily()
    {
        var report = Validate(Head
            + "0 @I1@ INDI\n1 HUSB @I2@\n0 @I2@ INDI\n0 TRLR\n");
        report.RuleCountOf("TAG-CONTEXT").Should().Be(1);
    }

    [Fact]
    public void Pointers_Unresolved_And_Reciprocity()
    {
        var report = Validate(Head
            + "0 @I1@ INDI\n1 NAME Dad /Smith/\n"
            + "0 @F1@ FAM\n1 HUSB @I1@\n1 CHIL @I9@\n0 TRLR\n");
        report.RuleCountOf("PTR-UNRESOLVED").Should().Be(1);
        // HUSB without FAMS back-link.
        report.RuleCountOf("PTR-RECIPROCITY").Should().Be(1);
    }

    [Fact]
    public void Dates_Unparseable_And_DeathBeforeBirth()
    {
        var report = Validate(Head
            + "0 @I1@ INDI\n1 NAME John /Smith/\n"
            + "1 BIRT\n2 DATE 1 JAN 1950\n"
            + "1 DEAT\n2 DATE 1 JAN 1940\n"
            + "1 BURI\n2 DATE sometime last spring\n0 TRLR\n");
        report.RuleCountOf("DATE-DEATH-BEFORE-BIRTH").Should().Be(1);
        report.RuleCountOf("DATE-UNPARSEABLE").Should().Be(1);
    }

    [Fact]
    public void Dates_ParentTooYoung_And_BirthAfterMotherDeath()
    {
        var report = Validate(Head
            + "0 @I1@ INDI\n1 NAME Mom /Smith/\n1 BIRT\n2 DATE 1 JAN 1950\n"
            + "1 DEAT\n2 DATE 1 JAN 1960\n1 FAMS @F1@\n"
            + "0 @I2@ INDI\n1 NAME Kid /Smith/\n1 BIRT\n2 DATE 1 JAN 1961\n"
            + "1 FAMC @F1@\n"
            + "0 @F1@ FAM\n1 WIFE @I1@\n1 CHIL @I2@\n0 TRLR\n");
        report.RuleCountOf("DATE-BIRTH-AFTER-MOTHER-DEATH").Should().Be(1);
        report.RuleCountOf("DATE-PARENT-TOO-YOUNG").Should().Be(1);
    }

    [Fact]
    public void Duplicates_Person_And_MarkerGuids()
    {
        const string guid = "AAAAAAAA-BBBB-CCCC-DDDD-EEEEEEEEEEEE";
        var report = Validate(Head
            + "0 @I1@ INDI\n1 NAME John /Smith/\n1 BIRT\n2 DATE 1 JAN 1900\n"
            + "1 DEAT\n2 DATE 1 JAN 1980\n"
            + $"1 EVEN\n2 TYPE DNA Markers\n2 NOTE {guid}\n"
            + "0 @I2@ INDI\n1 NAME John /Smith/\n1 BIRT\n2 DATE 1 JAN 1900\n"
            + "1 DEAT\n2 DATE 1 JAN 1980\n"
            + $"1 _DNA {guid}\n0 TRLR\n");
        report.RuleCountOf("DUP-PERSON").Should().Be(1);
        report.Stats.DuplicatePersonGroups.Should().Be(1);
        report.RuleCountOf("DUP-MARKER-GUID-ACROSS-PEOPLE").Should().Be(1);
        report.Stats.DnaMarkersEvents.Should().Be(1);
        report.Stats.DnaMarkersUniqueGuids.Should().Be(1);
    }

    [Fact]
    public void Duplicates_MarkerGuidSamePerson()
    {
        const string guid = "AAAAAAAA-BBBB-CCCC-DDDD-EEEEEEEEEEEE";
        var report = Validate(Head
            + $"0 @I1@ INDI\n1 _DNA {guid}\n1 _DNA {guid}\n0 TRLR\n");
        report.RuleCountOf("DUP-MARKER-GUID-SAME-PERSON").Should().Be(1);
    }

    [Fact]
    public void Header_MissingPieces()
    {
        var report = Validate("0 HEAD\n0 TRLR\n");
        report.RuleCountOf("HDR-NO-GEDC-VERS").Should().Be(1);
        report.RuleCountOf("HDR-NO-CHAR").Should().Be(1);
        report.RuleCountOf("HDR-NO-SOUR").Should().Be(1);
    }

    [Fact]
    public void Toggles_And_ExampleCap()
    {
        var gedcom = Head + string.Concat(Enumerable.Range(0, 20)
            .Select(i => $"0 @I{i}@ INDI\n1 FOOBAR x\n")) + "0 TRLR\n";
        var capped = Validate(gedcom,
            new GedcomValidationOptions { MaxExamplesPerRule = 3 });
        capped.RuleCountOf("TAG-UNKNOWN").Should().Be(20);
        capped.Rules.Single(r => r.RuleId == "TAG-UNKNOWN")
            .Examples.Should().HaveCount(3);

        var off = Validate(gedcom,
            new GedcomValidationOptions { Tags = false });
        off.RuleCountOf("TAG-UNKNOWN").Should().Be(0);
    }

    [Fact]
    public void Living_Names_Masked_In_Examples()
    {
        var report = Validate(Head
            + "0 @I1@ INDI\n1 NAME Young /Person/\n1 BIRT\n2 DATE 1 JAN 1990\n"
            + "0 @F1@ FAM\n1 HUSB @I1@\n0 TRLR\n");
        var examples = report.Rules
            .SelectMany(r => r.Examples).Select(e => e.Message);
        examples.Should().NotContain(m => m.Contains("Young"));
        examples.Should().Contain(m => m.Contains("Living (@I1@)"));
    }

    [Theory]
    [InlineData("5 DEC 1967", "5 DEC 1967")]
    [InlineData("1967-12-05", "5 DEC 1967")]
    [InlineData("Dec 5, 1967", "5 DEC 1967")]
    [InlineData("ABT 1900", "ABT 1900")]
    [InlineData("BET 1900 AND 1910", "BET 1900 AND 1910")]
    public void DateParser_Normalizes(string input, string expected)
    {
        GedcomDateValueParser.TryParse(input, out var date).Should().BeTrue();
        date!.Normalized.Should().Be(expected);
    }
}
