using FluentAssertions;
using Genealogy.Gedcom.Mappers;
using Genealogy.Gedcom.Parsing;
using Xunit;

namespace Genealogy.Gedcom.Tests.Mappers;

public sealed class GedcomEndToEndMapperTests
{
    [Fact]
    public void Parse_And_Map_Should_Create_People_And_Family()
    {
        var file = Path.Combine(
            Path.GetTempPath(),
            $"{Guid.NewGuid()}.ged");

        try
        {
            File.WriteAllText(
                file,
"""
0 HEAD
1 SOUR UnitTest
1 GEDC
2 VERS 5.5.1

0 @I1@ INDI
1 NAME John /Smith/
1 SEX M
1 FAMS @F1@

0 @I2@ INDI
1 NAME Mary /Jones/
1 SEX F
1 FAMS @F1@

0 @I3@ INDI
1 NAME Billy /Smith/
1 SEX M
1 FAMC @F1@

0 @F1@ FAM
1 HUSB @I1@
1 WIFE @I2@
1 CHIL @I3@
1 MARR
2 DATE 1 JAN 1990

0 TRLR
""");

            var reader = new GedcomReader();

            var parseResult =
                reader.Parse(file);

            parseResult.HasErrors
                .Should()
                .BeFalse(
                    string.Join(
                        Environment.NewLine,
                        parseResult.Issues.Select(x => x.Message)));

            parseResult.Document
                .Should()
                .NotBeNull();

            var document =
                parseResult.Document!;

            var people =
                GedcomDocumentMapper
                    .MapIndividuals(document);

            var families =
                GedcomDocumentMapper
                    .MapFamilies(document);

            people.Should()
                .HaveCount(3);

            families.Should()
                .HaveCount(1);

            var john =
                people.Single(
                    p => p.XrefId == "@I1@");

            var mary =
                people.Single(
                    p => p.XrefId == "@I2@");

            var billy =
                people.Single(
                    p => p.XrefId == "@I3@");

            john.GivenName.Should()
                .Be("John");

            john.Surname.Should()
                .Be("Smith");

            mary.GivenName.Should()
                .Be("Mary");

            mary.Surname.Should()
                .Be("Jones");

            billy.GivenName.Should()
                .Be("Billy");

            var family =
                families.Single();

            family.XrefId.Should()
                .Be("@F1@");

            family.HusbandRef.Should()
                .Be("@I1@");

            family.WifeRef.Should()
                .Be("@I2@");

            family.ChildRefs.Should()
                .ContainSingle();

            family.ChildRefs[0]
                .Should()
                .Be("@I3@");

            family.MarriageDate.Should()
                .Be("1 JAN 1990");
        }
        finally
        {
            if (File.Exists(file))
            {
                File.Delete(file);
            }
        }
    }

    [Fact]
    public void Parse_And_Map_Should_Preserve_Family_Links()
    {
        var file = Path.Combine(
            Path.GetTempPath(),
            $"{Guid.NewGuid()}.ged");

        try
        {
            File.WriteAllText(
                file,
"""
0 HEAD
0 @I1@ INDI
1 NAME Father /Smith/
1 FAMS @F1@

0 @I2@ INDI
1 NAME Child /Smith/
1 FAMC @F1@

0 @F1@ FAM
1 HUSB @I1@
1 CHIL @I2@

0 TRLR
""");

            var document =
                new GedcomReader()
                    .Parse(file)
                    .Document!;

            var people =
                GedcomDocumentMapper
                    .MapIndividuals(document);

            var father =
                people.Single(
                    p => p.XrefId == "@I1@");

            var child =
                people.Single(
                    p => p.XrefId == "@I2@");

            father.FamilySpouseRefs
                .Should()
                .ContainSingle()
                .Which.Should()
                .Be("@F1@");

            child.FamilyChildRefs
                .Should()
                .ContainSingle()
                .Which.Should()
                .Be("@F1@");
        }
        finally
        {
            if (File.Exists(file))
            {
                File.Delete(file);
            }
        }
    }
}
