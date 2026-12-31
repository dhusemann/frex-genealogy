using FluentAssertions;
using Genealogy.Gedcom.Models;
using Genealogy.Gedcom.Parsing;
using Genealogy.Gedcom.Validation;
using Xunit;

namespace Genealogy.Gedcom.Tests.Parsing;

public sealed class GedcomCustomTagAndTextTests
{
    [Fact]
    public void Custom_Tag_Should_Not_Generate_Warning()
    {
        var document = new GedcomDocument();

        document.Roots.Add(
            new GedcomNode
            {
                Tag = "_DNA",
                Value = "23andMe"
            });

        var result = new GedcomParseResult();

        var validator = new Gedcom551TagValidator();

        validator.Validate(
            document,
            result);

        result.Issues.Should().BeEmpty();
    }

    [Fact]
    public void Custom_Tag_Should_Be_Preserved()
    {
        var node = new GedcomNode
        {
            Tag = "_UID",
            Value = "ABC123"
        };

        node.Tag.Should().Be("_UID");

        node.Value.Should().Be("ABC123");
    }

    [Fact]
    public void Conc_Should_Append_Text()
    {
        var note = new GedcomNode
        {
            Tag = "NOTE",
            Value = "John"
        };

        note.Children.Add(
            new GedcomNode
            {
                Tag = "CONC",
                Value = " Smith"
            });

        var document = new GedcomDocument();

        document.Roots.Add(note);

        GedcomTextProcessor.Process(document);

        note.Value.Should()
            .Be("John Smith");
    }

    [Fact]
    public void Multiple_Conc_Should_Append_In_Order()
    {
        var note = new GedcomNode
        {
            Tag = "NOTE",
            Value = "John"
        };

        note.Children.Add(
            new GedcomNode
            {
                Tag = "CONC",
                Value = " Smith"
            });

        note.Children.Add(
            new GedcomNode
            {
                Tag = "CONC",
                Value = " Jr."
            });

        var document = new GedcomDocument();

        document.Roots.Add(note);

        GedcomTextProcessor.Process(document);

        note.Value.Should()
            .Be("John Smith Jr.");
    }

    [Fact]
    public void Cont_Should_Insert_Newline()
    {
        var note = new GedcomNode
        {
            Tag = "NOTE",
            Value = "Line1"
        };

        note.Children.Add(
            new GedcomNode
            {
                Tag = "CONT",
                Value = "Line2"
            });

        var document = new GedcomDocument();

        document.Roots.Add(note);

        GedcomTextProcessor.Process(document);

        note.Value.Should()
            .Be($"Line1{Environment.NewLine}Line2");
    }

    [Fact]
    public void Multiple_Cont_Should_Preserve_Line_Order()
    {
        var note = new GedcomNode
        {
            Tag = "NOTE",
            Value = "Line1"
        };

        note.Children.Add(
            new GedcomNode
            {
                Tag = "CONT",
                Value = "Line2"
            });

        note.Children.Add(
            new GedcomNode
            {
                Tag = "CONT",
                Value = "Line3"
            });

        var document = new GedcomDocument();

        document.Roots.Add(note);

        GedcomTextProcessor.Process(document);

        note.Value.Should()
            .Be(
                $"Line1{Environment.NewLine}" +
                $"Line2{Environment.NewLine}" +
                $"Line3");
    }

    [Fact]
    public void Conc_And_Cont_Should_Be_Combined_Correctly()
    {
        var note = new GedcomNode
        {
            Tag = "NOTE",
            Value = "First"
        };

        note.Children.Add(
            new GedcomNode
            {
                Tag = "CONC",
                Value = " Line"
            });

        note.Children.Add(
            new GedcomNode
            {
                Tag = "CONT",
                Value = "Second Line"
            });

        note.Children.Add(
            new GedcomNode
            {
                Tag = "CONC",
                Value = " Continued"
            });

        var document = new GedcomDocument();

        document.Roots.Add(note);

        GedcomTextProcessor.Process(document);

        note.Value.Should()
            .Be(
                $"First Line{Environment.NewLine}" +
                $"Second Line Continued");
    }

    [Fact]
    public void Parser_Should_Preserve_Custom_Tag_Line()
    {
        var line =
            GedcomLineParser.Parse(
                "1 _DNA 23andMe",
                1);

        line.Tag.Should()
            .Be("_DNA");

        line.Value.Should()
            .Be("23andMe");
    }
}
