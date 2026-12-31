using FluentAssertions;
using Genealogy.Gedcom.Parsing;
using Xunit;

namespace Genealogy.Gedcom.Tests.Parsing;

public sealed class GedcomLineParserTests
{
    [Fact]
    public void Parse_Should_Parse_Head_Record()
    {
        var result =
            GedcomLineParser.Parse(
                "0 HEAD",
                1);

        result.Level.Should().Be(0);
        result.Tag.Should().Be("HEAD");
        result.XrefId.Should().BeNull();
        result.Value.Should().BeNull();
    }

    [Fact]
    public void Parse_Should_Parse_Individual_Record()
    {
        var result =
            GedcomLineParser.Parse(
                "0 @I1@ INDI",
                1);

        result.Level.Should().Be(0);
        result.XrefId.Should().Be("@I1@");
        result.Tag.Should().Be("INDI");
    }

    [Fact]
    public void Parse_Should_Parse_Value()
    {
        var result =
            GedcomLineParser.Parse(
                "1 NAME John /Smith/",
                1);

        result.Tag.Should().Be("NAME");
        result.Value.Should().Be(
            "John /Smith/");
    }

    [Fact]
    public void Parse_Should_Throw_For_Invalid_Level()
    {
        var action = () =>
            GedcomLineParser.Parse(
                "X HEAD",
                1);

        action.Should()
            .Throw<FormatException>();
    }
}
