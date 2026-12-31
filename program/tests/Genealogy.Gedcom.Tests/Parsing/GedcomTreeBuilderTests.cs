using FluentAssertions;
using Genealogy.Gedcom.Models;
using Genealogy.Gedcom.Parsing;
using Xunit;

namespace Genealogy.Gedcom.Tests.Parsing;

public sealed class GedcomTreeBuilderTests
{
    [Fact]
    public void Build_Should_Create_Node_Hierarchy()
    {
        var lines = new[]
        {
            new GedcomLine
            {
                Level = 0,
                Tag = "INDI",
                XrefId = "@I1@"
            },
            new GedcomLine
            {
                Level = 1,
                Tag = "NAME",
                Value = "John /Smith/"
            }
        };

        var builder = new GedcomTreeBuilder();

        var doc = builder.Build(lines);

        doc.Roots.Should().HaveCount(1);

        var indi = doc.Roots[0];

        indi.Tag.Should().Be("INDI");

        indi.Children.Should()
            .ContainSingle();

        indi.Children[0].Tag
            .Should().Be("NAME");
    }

    [Fact]
    public void Build_Should_Register_Records()
    {
        var lines = new[]
        {
            new GedcomLine
            {
                Level = 0,
                XrefId = "@I1@",
                Tag = "INDI"
            }
        };

        var doc =
            new GedcomTreeBuilder()
                .Build(lines);

        doc.Records
            .ContainsKey("@I1@")
            .Should()
            .BeTrue();
    }
}
