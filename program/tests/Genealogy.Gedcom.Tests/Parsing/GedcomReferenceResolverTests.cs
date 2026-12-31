using FluentAssertions;
using Genealogy.Gedcom.Models;
using Genealogy.Gedcom.Parsing;
using Xunit;

namespace Genealogy.Gedcom.Tests.Parsing;

public sealed class GedcomReferenceResolverTests
{
    [Fact]
    public void Validate_Should_Pass_For_Valid_Reference()
    {
        var doc = new GedcomDocument();

        var person = new GedcomNode
        {
            XrefId = "@I1@",
            Tag = "INDI"
        };

        doc.Roots.Add(person);

        doc.Records["@I1@"] = person;

        var family = new GedcomNode
        {
            Tag = "FAM"
        };

        family.Children.Add(
            new GedcomNode
            {
                Tag = "HUSB",
                Value = "@I1@"
            });

        doc.Roots.Add(family);

        var result =
            new GedcomParseResult
            {
                Document = doc
            };

        new GedcomReferenceResolver()
            .Validate(doc, result);

        result.HasErrors
            .Should()
            .BeFalse();
    }

    [Fact]
    public void Validate_Should_Report_Broken_Reference()
    {
        var doc = new GedcomDocument();

        var family = new GedcomNode
        {
            Tag = "FAM"
        };

        family.Children.Add(
            new GedcomNode
            {
                Tag = "HUSB",
                Value = "@I999@"
            });

        doc.Roots.Add(family);

        var result =
            new GedcomParseResult
            {
                Document = doc
            };

        new GedcomReferenceResolver()
            .Validate(doc, result);

        result.HasErrors
            .Should()
            .BeTrue();
    }
}
