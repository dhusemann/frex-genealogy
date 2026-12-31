using FluentAssertions;
using Genealogy.Gedcom.Parsing;
using Xunit;

namespace Genealogy.Gedcom.Tests.Parsing;

public sealed class GedcomReaderTests
{
    [Fact]
    public void Parse_Should_Read_Minimal_Gedcom()
    {
        var file =
            Path.GetTempFileName();

        File.WriteAllText(
            file,
"""
0 HEAD
0 @I1@ INDI
1 NAME John /Smith/
0 TRLR
""");

        var reader = new GedcomReader();

        var result =
            reader.Parse(file);

        result.HasErrors
            .Should()
            .BeFalse();

        result.Document!
            .Individuals
            .Should()
            .HaveCount(1);
    }
}
