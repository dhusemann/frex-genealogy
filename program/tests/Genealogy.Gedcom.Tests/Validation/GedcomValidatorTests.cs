using FluentAssertions;
using Genealogy.Gedcom.Models;
using Genealogy.Gedcom.Validation;
using Xunit;

namespace Genealogy.Gedcom.Tests.Validation;

public sealed class GedcomValidatorTests
{
    [Fact]
    public void Validate_Should_Accept_Minimal_Valid_Document()
    {
        var doc = new GedcomDocument();

        doc.Roots.Add(
            new GedcomNode
            {
                Tag = "HEAD"
            });

        doc.Roots.Add(
            new GedcomNode
            {
                Tag = "TRLR"
            });

        var result = new GedcomParseResult();

        new GedcomValidator()
            .Validate(doc, result);

        result.HasErrors
            .Should()
            .BeFalse();
    }

    [Fact]
    public void Validate_Should_Report_Missing_Head()
    {
        var doc = new GedcomDocument();

        doc.Roots.Add(
            new GedcomNode
            {
                Tag = "TRLR"
            });

        var result =
            new GedcomParseResult();

        new GedcomValidator()
            .Validate(doc, result);

        result.HasErrors
            .Should()
            .BeTrue();
    }
}
