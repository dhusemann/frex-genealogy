using FluentAssertions;
using Genealogy.Gedcom.Mappers;
using Genealogy.Gedcom.Models;
using Xunit;

namespace Genealogy.Gedcom.Tests.Mappers;

public sealed class IndividualMapperTests
{
    [Fact]
    public void Map_Should_Map_Basic_Individual()
    {
        var indi = new GedcomNode
        {
            Tag = "INDI",
            XrefId = "@I1@"
        };

        indi.Children.Add(
            new GedcomNode
            {
                Tag = "NAME",
                Value = "John /Smith/"
            });

        indi.Children.Add(
            new GedcomNode
            {
                Tag = "SEX",
                Value = "M"
            });

        var person =
            IndividualMapper.Map(indi);

        person.XrefId.Should()
            .Be("@I1@");

        person.GivenName.Should()
            .Be("John");

        person.Surname.Should()
            .Be("Smith");

        person.Sex.Should()
            .Be("M");
    }

    [Fact]
    public void Map_Should_Map_Birth_Date()
    {
        var birth = new GedcomNode
        {
            Tag = "BIRT"
        };

        birth.Children.Add(
            new GedcomNode
            {
                Tag = "DATE",
                Value = "1 JAN 1900"
            });

        var indi = new GedcomNode
        {
            Tag = "INDI",
            XrefId = "@I1@"
        };

        indi.Children.Add(birth);

        var person =
            IndividualMapper.Map(indi);

        person.BirthDate.Should()
            .Be("1 JAN 1900");
    }

    [Fact]
    public void Map_Should_Map_Death_Date()
    {
        var death = new GedcomNode
        {
            Tag = "DEAT"
        };

        death.Children.Add(
            new GedcomNode
            {
                Tag = "DATE",
                Value = "15 FEB 1980"
            });

        var indi = new GedcomNode
        {
            Tag = "INDI"
        };

        indi.Children.Add(death);

        var person =
            IndividualMapper.Map(indi);

        person.DeathDate.Should()
            .Be("15 FEB 1980");
    }

    [Fact]
    public void Map_Should_Map_Family_References()
    {
        var indi = new GedcomNode
        {
            Tag = "INDI"
        };

        indi.Children.Add(
            new GedcomNode
            {
                Tag = "FAMC",
                Value = "@F1@"
            });

        indi.Children.Add(
            new GedcomNode
            {
                Tag = "FAMS",
                Value = "@F2@"
            });

        var person =
            IndividualMapper.Map(indi);

        person.FamilyChildRefs.Should()
            .ContainSingle()
            .Which.Should()
            .Be("@F1@");

        person.FamilySpouseRefs.Should()
            .ContainSingle()
            .Which.Should()
            .Be("@F2@");
    }

    [Fact]
    public void Map_Should_Handle_Name_Without_Surname()
    {
        var indi = new GedcomNode
        {
            Tag = "INDI"
        };

        indi.Children.Add(
            new GedcomNode
            {
                Tag = "NAME",
                Value = "Cher"
            });

        var person =
            IndividualMapper.Map(indi);

        person.GivenName.Should()
            .Be("Cher");

        person.Surname.Should()
            .BeEmpty();
    }

    [Fact]
    public void Map_Should_Throw_For_Non_Indi_Record()
    {
        var node = new GedcomNode
        {
            Tag = "FAM"
        };

        var action =
            () => IndividualMapper.Map(node);

        action.Should()
            .Throw<ArgumentException>();
    }
}
