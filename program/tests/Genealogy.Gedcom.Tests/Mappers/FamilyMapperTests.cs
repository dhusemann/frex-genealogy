using FluentAssertions;
using Genealogy.Gedcom.Mappers;
using Genealogy.Gedcom.Models;
using Xunit;

namespace Genealogy.Gedcom.Tests.Mappers;

public sealed class FamilyMapperTests
{
    [Fact]
    public void Map_Should_Map_Family_Record()
    {
        var fam = new GedcomNode
        {
            Tag = "FAM",
            XrefId = "@F1@"
        };

        fam.Children.Add(
            new GedcomNode
            {
                Tag = "HUSB",
                Value = "@I1@"
            });

        fam.Children.Add(
            new GedcomNode
            {
                Tag = "WIFE",
                Value = "@I2@"
            });

        fam.Children.Add(
            new GedcomNode
            {
                Tag = "CHIL",
                Value = "@I3@"
            });

        var family =
            FamilyMapper.Map(fam);

        family.XrefId.Should()
            .Be("@F1@");

        family.HusbandRef.Should()
            .Be("@I1@");

        family.WifeRef.Should()
            .Be("@I2@");

        family.ChildRefs.Should()
            .ContainSingle()
            .Which.Should()
            .Be("@I3@");
    }

    [Fact]
    public void Map_Should_Map_Marriage_Date()
    {
        var marriage = new GedcomNode
        {
            Tag = "MARR"
        };

        marriage.Children.Add(
            new GedcomNode
            {
                Tag = "DATE",
                Value = "1 JAN 1950"
            });

        var fam = new GedcomNode
        {
            Tag = "FAM"
        };

        fam.Children.Add(marriage);

        var family =
            FamilyMapper.Map(fam);

        family.MarriageDate.Should()
            .Be("1 JAN 1950");
    }

    [Fact]
    public void Map_Should_Map_Divorce_Date()
    {
        var divorce = new GedcomNode
        {
            Tag = "DIV"
        };

        divorce.Children.Add(
            new GedcomNode
            {
                Tag = "DATE",
                Value = "1 JAN 1970"
            });

        var fam = new GedcomNode
        {
            Tag = "FAM"
        };

        fam.Children.Add(divorce);

        var family =
            FamilyMapper.Map(fam);

        family.DivorceDate.Should()
            .Be("1 JAN 1970");
    }

    [Fact]
    public void Map_Should_Map_Multiple_Children()
    {
        var fam = new GedcomNode
        {
            Tag = "FAM"
        };

        fam.Children.Add(
            new GedcomNode
            {
                Tag = "CHIL",
                Value = "@I1@"
            });

        fam.Children.Add(
            new GedcomNode
            {
                Tag = "CHIL",
                Value = "@I2@"
            });

        var family =
            FamilyMapper.Map(fam);

        family.ChildRefs.Should()
            .HaveCount(2);

        family.ChildRefs.Should()
            .Contain("@I1@");

        family.ChildRefs.Should()
            .Contain("@I2@");
    }

    [Fact]
    public void Map_Should_Throw_For_Non_Family_Record()
    {
        var node = new GedcomNode
        {
            Tag = "INDI"
        };

        var action =
            () => FamilyMapper.Map(node);

        action.Should()
            .Throw<ArgumentException>();
    }
}
