using FluentAssertions;
using Genealogy.Gedcom.Models;
using Genealogy.Gedcom.Parsing;
using Xunit;

namespace Genealogy.Gedcom.Tests.Parsing;

public sealed class GedcomConcContTests
{
    [Fact]
    public void Process_Should_Append_Conc_Text()
    {
        var note = new GedcomNode
        {
            Tag = "NOTE",
            Value = "Hello"
        };

        note.Children.Add(
            new GedcomNode
            {
                Tag = "CONC",
                Value = " World"
            });

        var doc = new GedcomDocument();

        doc.Roots.Add(note);

        GedcomTextProcessor.Process(doc);

        note.Value.Should()
            .Be("Hello World");
    }

    [Fact]
    public void Process_Should_Append_Multiple_Conc_Lines()
    {
        var note = new GedcomNode
        {
            Tag = "NOTE",
            Value = "A"
        };

        note.Children.Add(
            new GedcomNode
            {
                Tag = "CONC",
                Value = "B"
            });

        note.Children.Add(
            new GedcomNode
            {
                Tag = "CONC",
                Value = "C"
            });

        var doc = new GedcomDocument();

        doc.Roots.Add(note);

        GedcomTextProcessor.Process(doc);

        note.Value.Should()
            .Be("ABC");
    }

    [Fact]
    public void Process_Should_Append_Cont_Text()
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

        var doc = new GedcomDocument();

        doc.Roots.Add(note);

        GedcomTextProcessor.Process(doc);

        note.Value.Should()
            .Be($"Line1{Environment.NewLine}Line2");
    }

    [Fact]
    public void Process_Should_Append_Multiple_Cont_Lines()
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

        var doc = new GedcomDocument();

        doc.Roots.Add(note);

        GedcomTextProcessor.Process(doc);

        note.Value.Should()
            .Be(
                $"Line1{Environment.NewLine}" +
                $"Line2{Environment.NewLine}" +
                $"Line3");
    }

    [Fact]
    public void Process_Should_Handle_Mixed_Conc_And_Cont()
    {
        var note = new GedcomNode
        {
            Tag = "NOTE",
            Value = "Line1"
        };

        note.Children.Add(
            new GedcomNode
            {
                Tag = "CONC",
                Value = "A"
            });

        note.Children.Add(
            new GedcomNode
            {
                Tag = "CONT",
                Value = "Line2"
            });

        note.Children.Add(
            new GedcomNode
            {
                Tag = "CONC",
                Value = "B"
            });

        var doc = new GedcomDocument();

        doc.Roots.Add(note);

        GedcomTextProcessor.Process(doc);

        note.Value.Should()
            .Be(
                $"Line1A{Environment.NewLine}Line2B");
    }
}
