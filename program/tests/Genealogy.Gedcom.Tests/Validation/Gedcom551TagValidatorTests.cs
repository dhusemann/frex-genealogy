using FluentAssertions;
using Genealogy.Gedcom.Models;
using Genealogy.Gedcom.Validation;
using Xunit;

namespace Genealogy.Gedcom.Tests.Validation;

public sealed class Gedcom551TagValidatorTests
{
    [Fact]
    public void Validate_Should_Allow_Known_Tag()
    {
        var doc = new GedcomDocument();

        doc.Roots.Add(
            new GedcomNode
            {
                Tag = "HEAD"
            });

        var result = new GedcomParseResult();

        new Gedcom551TagValidator()
            .Validate(doc, result);

        result.Issues.Should()
            .BeEmpty();
    }

    [Fact]
    public void Validate_Should_Allow_Custom_Tag()
    {
        var doc = new GedcomDocument();

        doc.Roots.Add(
            new GedcomNode
            {
                Tag = "_DNA"
            });

        var result = new GedcomParseResult();

        new Gedcom551TagValidator()
            .Validate(doc, result);

        result.Issues.Should()
            .BeEmpty();
    }

    [Fact]
    public void Validate_Should_Report_Unknown_Tag()
    {
        var doc = new GedcomDocument();

        doc.Roots.Add(
            new GedcomNode
            {
                Tag = "INVALIDTAG"
            });

        var result = new GedcomParseResult();

        new Gedcom551TagValidator()
            .Validate(doc, result);

        result.Issues.Should()
            .ContainSingle();
    }
}
