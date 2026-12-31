using FluentAssertions;
using Genealogy.Gedcom.Models;
using Genealogy.Gedcom.Validation;
using Xunit;

namespace Genealogy.Gedcom.Tests.Validation;

public sealed class GedcomCustomTagTests
{
    [Fact]
    public void Validate_Should_Allow_Custom_Tag_On_Record()
    {
        var doc = new GedcomDocument();

        var indi = new GedcomNode
        {
            Tag = "INDI"
        };

        indi.Children.Add(
            new GedcomNode
            {
                Tag = "_DNA",
                Value = "23ANDME"
            });

        doc.Roots.Add(indi);

        var result = new GedcomParseResult();

        new Gedcom551TagValidator()
            .Validate(doc, result);

        result.Issues.Should()
            .BeEmpty();
    }

    [Fact]
    public void Validate_Should_Allow_Multiple_Custom_Tags()
    {
        var doc = new GedcomDocument();

        var indi = new GedcomNode
        {
            Tag = "INDI"
        };

        indi.Children.Add(
            new GedcomNode
            {
                Tag = "_UID",
                Value = "12345"
            });

        indi.Children.Add(
            new GedcomNode
            {
                Tag = "_APID",
                Value = "ABCDEF"
            });

        indi.Children.Add(
            new GedcomNode
            {
                Tag = "_DNA",
                Value = "ANCESTRY"
            });

        doc.Roots.Add(indi);

        var result = new GedcomParseResult();

        new Gedcom551TagValidator()
            .Validate(doc, result);

        result.Issues.Should()
            .BeEmpty();
    }

    [Fact]
    public void Validate_Should_Report_NonStandard_Tag_Without_Underscore()
    {
        var doc = new GedcomDocument();

        doc.Roots.Add(
            new GedcomNode
            {
                Tag = "FOOBAR"
            });

        var result = new GedcomParseResult();

        new Gedcom551TagValidator()
            .Validate(doc, result);

        result.Issues.Should()
            .ContainSingle(i =>
                i.Severity == GedcomSeverity.Warning);
    }
}
