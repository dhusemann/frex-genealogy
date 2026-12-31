using FluentAssertions;
using Genealogy.Graph;
using Genealogy.Graph.Cypher;
using Genealogy.Graph.Display;
using Genealogy.Graph.Edges;
using Xunit;

namespace Genealogy.Graph.Tests;

public class RelationshipKindTests
{
    // Clara: biological mother Margaret Rose (2), adoptive parents Walter (3)
    // and Agnes (4); Walter's father (5) is legal-line only, Clara
    // Margaret Rose's father Henry (6) is DNA-line. project author (1) is Clara's son.
    private static ParentOf[] Edges() =>
    [
        new(new EdgeId(1), new NodeId(7), new NodeId(1), RelationshipKind.Biological), // Clara -> project author
        new(new EdgeId(2), new NodeId(2), new NodeId(7), RelationshipKind.Biological), // Margaret Rose -> Clara
        new(new EdgeId(3), new NodeId(3), new NodeId(7), RelationshipKind.Adoptive),   // Walter -> Clara
        new(new EdgeId(4), new NodeId(4), new NodeId(7), RelationshipKind.Adoptive),   // Agnes -> Clara
        new(new EdgeId(5), new NodeId(5), new NodeId(3), RelationshipKind.Biological), // Walter's father -> Walter
        new(new EdgeId(6), new NodeId(6), new NodeId(2), RelationshipKind.Biological), // Henry -> Margaret Rose
        new(new EdgeId(7), new NodeId(8), new NodeId(1), RelationshipKind.Step),       // step-parent -> project author
        new(new EdgeId(8), new NodeId(9), new NodeId(1), RelationshipKind.LegalGuardian),
        new(new EdgeId(9), new NodeId(10), new NodeId(1), RelationshipKind.Foster),
        new(new EdgeId(10), new NodeId(11), new NodeId(1)),                            // Unknown default
    ];

    [Fact]
    public void DnaAncestorsBiologicalOnly()
    {
        var ancestors = PedigreeTraversal.BiologicalAncestors(new NodeId(1), Edges());
        ancestors.Should().BeEquivalentTo([new NodeId(7), new NodeId(2), new NodeId(6)]);
        PedigreeTraversal.DnaPathExists(new NodeId(1), new NodeId(6), Edges()).Should().BeTrue();
        PedigreeTraversal.DnaPathExists(new NodeId(1), new NodeId(3), Edges()).Should().BeFalse();
    }

    [Fact]
    public void LegalAncestorsIncludeAdoptiveAndGuardianNotStepFoster()
    {
        var ancestors = PedigreeTraversal.LegalAncestors(new NodeId(1), Edges());
        ancestors.Should().Contain([new NodeId(3), new NodeId(4), new NodeId(9), new NodeId(2)]);
        ancestors.Should().NotContain([new NodeId(8), new NodeId(10), new NodeId(11)]);
        // Walter's biological father is on the legal line through Walter.
        ancestors.Should().Contain(new NodeId(5));
    }

    [Fact]
    public void FiltersShowHideByKind()
    {
        TreeViewFilter.BiologicalOnly.Apply(Edges()).Should().HaveCount(4);
        TreeViewFilter.LegalOnly.Apply(Edges()).Should().HaveCount(7);
        TreeViewFilter.All.Apply(Edges()).Should().HaveCount(10);
        TreeViewFilter.For(TreeViewMode.Legal).Shows(RelationshipKind.Adoptive).Should().BeTrue();
        TreeViewFilter.For(TreeViewMode.Biological).Shows(RelationshipKind.Adoptive).Should().BeFalse();
    }

    [Fact]
    public void IconsAndLineStylesPerKind()
    {
        TreeIcons.For(RelationshipKind.Biological).LineStyle.Should().Be(TreeLineStyle.Solid);
        TreeIcons.For(RelationshipKind.Adoptive).LineStyle.Should().Be(TreeLineStyle.Dashed);
        TreeIcons.For(RelationshipKind.LegalGuardian).Badge.Name.Should().Be("legal-guardian");
        TreeIcons.For(RelationshipKind.Foster).LineStyle.Should().Be(TreeLineStyle.Dotted);
        TreeIcons.Legend.Should().HaveCount(6);
        TreeIcons.Legend.Select(d => d.Badge.Name).Should().OnlyHaveUniqueItems();
        TreeIcons.DnaTested.Name.Should().Be("dna-tested");
        TreeIcons.ReconstructedKit.Tooltip.Should().Contain("never tested");
    }

    [Fact]
    public void RulesAndParse()
    {
        RelationshipKind.Biological.PassesDna().Should().BeTrue();
        RelationshipKind.Adoptive.PassesDna().Should().BeFalse();
        RelationshipKind.Adoptive.IsLegal().Should().BeTrue();
        RelationshipKind.Step.IsLegal().Should().BeFalse();
        RelationshipKindRules.Parse("adopted").Should().Be(RelationshipKind.Adoptive);
        RelationshipKindRules.Parse("birth").Should().Be(RelationshipKind.Biological);
        RelationshipKindRules.Parse(null).Should().Be(RelationshipKind.Unknown);
    }

    [Fact]
    public void CypherParentOfKindProperties()
    {
        var graph = new CypherGraph();
        graph.AddNode("2", "Person", ("name", "Margaret Rose Vale"));
        graph.AddNode("3", "Person", ("name", "Walter Briar"));
        graph.AddNode("7", "Person", ("name", "Clara Ann"));
        graph.AddEdge(new ParentOf(new EdgeId(2), new NodeId(2), new NodeId(7), RelationshipKind.Biological));
        graph.AddEdge(new ParentOf(new EdgeId(3), new NodeId(3), new NodeId(7), RelationshipKind.Adoptive));

        var executor = new CypherExecutor(graph);
        executor.Execute(
                "MATCH (p:Person)-[r:PARENT_OF]->(c:Person) WHERE r.isBiological = true RETURN p.name AS parent")
            .Rows.Should().ContainSingle().Which["parent"].Should().Be("Margaret Rose Vale");
        executor.Execute(
                "MATCH (p:Person)-[:PARENT_OF {kind: 'Adoptive'}]->(c:Person) RETURN p.name AS parent")
            .Rows.Should().ContainSingle().Which["parent"].Should().Be("Walter Briar");
        executor.Execute(
                "MATCH (p:Person)-[r:PARENT_OF]->(c:Person) WHERE r.isLegal = true RETURN p.name AS parent")
            .Rows.Should().HaveCount(2);
    }

    [Fact]
    public void DescribeIncludesKind()
    {
        Edge edge = new ParentOf(new EdgeId(1), new NodeId(3), new NodeId(7), RelationshipKind.Adoptive);
        EdgeDescribe.Describe(edge).Should().Contain("Adoptive");
    }
}
