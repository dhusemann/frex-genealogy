using FluentAssertions;
using Genealogy.Gedcom.Mappers;
using Genealogy.Gedcom.Models;
using Xunit;

namespace Genealogy.Gedcom.Tests.Mappers;

public sealed class GedcomDocumentMapperTests
{
    [Fact]
    public void MapIndividuals_Should_Map_All_Individuals()
    {
        var doc = new GedcomDocument();

        doc.Roots.Add(
            new GedcomNode
            {
                Tag = "INDI",
                XrefId = "@I1@"
            });

        doc.Roots.Add(
            new GedcomNode
            {
                Tag = "INDI",
                XrefId = "@I2@"
            });

        var people =
            GedcomDocumentMapper
                .MapIndividuals(doc);

        people.Should()
            .HaveCount(2);
    }

    [Fact]
    public void MapFamilies_Should_Map_All_Families()
    {
        var doc = new GedcomDocument();

        doc.Roots.Add(
            new GedcomNode
            {
                Tag = "FAM",
                XrefId = "@F1@"
            });

        doc.Roots.Add(
            new GedcomNode
            {
                Tag = "FAM",
                XrefId = "@F2@"
            });

        var families =
            GedcomDocumentMapper
                .MapFamilies(doc);

        families.Should()
            .HaveCount(2);
    }

    [Fact]
    public void MapIndividuals_Should_Ignore_Non_Individuals()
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
                Tag = "INDI"
            });

        doc.Roots.Add(
            new GedcomNode
            {
                Tag = "TRLR"
            });

        var people =
            GedcomDocumentMapper
                .MapIndividuals(doc);

        people.Should()
            .HaveCount(1);
    }

    [Fact]
    public void MapFamilies_Should_Ignore_Non_Family_Records()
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
                Tag = "FAM"
            });

        doc.Roots.Add(
            new GedcomNode
            {
                Tag = "TRLR"
            });

        var families =
            GedcomDocumentMapper
                .MapFamilies(doc);

        families.Should()
            .HaveCount(1);
    }
}
