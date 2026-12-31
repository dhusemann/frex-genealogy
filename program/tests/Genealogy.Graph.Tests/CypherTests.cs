using FluentAssertions;
using Genealogy.Graph.Cypher;
using Xunit;

namespace Genealogy.Graph.Tests;

public class CypherTests
{
    private static CypherGraph SampleGraph()
    {
        var graph = new CypherGraph();
        graph.AddNode("eleanor", "Person", ("name", "Synthetic Grandmother"), ("birthYear", 1928L));
        graph.AddNode("robert", "Person", ("name", "Synthetic Father"), ("birthYear", 1948L));
        graph.AddNode("researcher", "Person", ("name", "Synthetic Researcher"), ("birthYear", 1967L));
        graph.AddNode("marlyn", "Person", ("name", "Synthetic Grandfather"));
        graph.AddNode("kit-researcher", "Kit", ("ownerName", "Project author"), ("service", "Ancestry"), ("tested", true), ("reconstructed", false));
        graph.AddNode("kit-eleanor-recon", "Kit", ("ownerName", "Eleanor"), ("tested", false), ("reconstructed", true));
        graph.AddNode("seg1", "Segment", ("chromosome", "7"), ("centimorgans", 42.5));
        graph.AddNode("wedding", "Event", ("type", "Marriage"), ("place", "Quincy"));
        graph.AddEdge("e1", "eleanor", "robert", "PARENT_OF");
        graph.AddEdge("e2", "marlyn", "robert", "PARENT_OF");
        graph.AddEdge("e3", "robert", "researcher", "PARENT_OF");
        graph.AddEdge("e4", "eleanor", "marlyn", "SPOUSE");
        graph.AddEdge("e5", "seg1", "eleanor", "SEGMENT_PASSES_THROUGH");
        graph.AddEdge("e6", "kit-researcher", "kit-eleanor-recon", "MATCH_TO",
            ("sharedCentimorgans", 1800.0), ("segmentCount", 40L));
        graph.AddEdge("e7", "eleanor", "wedding", "WITNESS", ("role", "Bride"));
        return graph;
    }

    [Fact]
    public void MatchParentWhereContainsReturnProperty()
    {
        var result = new CypherExecutor(SampleGraph()).Execute(
            "MATCH (p:Person)-[:PARENT_OF]->(c:Person) WHERE p.name CONTAINS 'Grandmother' RETURN c.name AS child");
        result.Rows.Should().ContainSingle().Which["child"].Should().Be("Synthetic Father");
    }

    [Fact]
    public void VariableLengthAncestors()
    {
        var result = new CypherExecutor(SampleGraph()).Execute(
            "MATCH (a:Person)-[:PARENT_OF*1..3]->(d:Person {name: 'Synthetic Researcher'}) RETURN DISTINCT a.name AS ancestor");
        result.Rows.Select(r => r["ancestor"]).Should()
            .BeEquivalentTo(["Synthetic Grandmother", "Synthetic Grandfather", "Synthetic Father"]);
    }

    [Fact]
    public void SegmentPassesThroughAndMatchTo()
    {
        var executor = new CypherExecutor(SampleGraph());
        executor.Execute(
                "MATCH (s:Segment)-[:SEGMENT_PASSES_THROUGH]->(p:Person) WHERE s.centimorgans > 40 RETURN p.name AS person")
            .Rows.Should().ContainSingle().Which["person"].Should().Be("Synthetic Grandmother");
        executor.Execute(
                "MATCH (a:Kit)-[m:MATCH_TO]-(b:Kit) WHERE b.reconstructed = true RETURN m.sharedCentimorgans AS cm")
            .Rows.Should().ContainSingle().Which["cm"].Should().Be(1800.0);
    }

    [Fact]
    public void InlinePropertiesLimitAndWitness()
    {
        var result = new CypherExecutor(SampleGraph()).Execute(
            "MATCH (p:Person)-[:WITNESS {role: 'Bride'}]->(e:Event) RETURN e.place AS place LIMIT 5");
        result.Rows.Should().ContainSingle().Which["place"].Should().Be("Quincy");
    }

    [Theory]
    [InlineData("CREATE (p:Person) RETURN p")]
    [InlineData("MATCH (p:Person) DELETE p RETURN p")]
    [InlineData("MATCH (p:Person) SET p.name = 'x' RETURN p")]
    [InlineData("MERGE (p:Person) RETURN p")]
    [InlineData("MATCH (p:Person) DETACH DELETE p")]
    public void WriteQueriesRejected(string cypher)
    {
        var act = () => new CypherExecutor(SampleGraph()).Execute(cypher);
        act.Should().Throw<CypherValidationException>();
    }

    [Fact]
    public void UnknownLabelAndTypeRejected()
    {
        var executor = new CypherExecutor(SampleGraph());
        ((Action)(() => executor.Execute("MATCH (p:Alien) RETURN p")))
            .Should().Throw<CypherValidationException>();
        ((Action)(() => executor.Execute("MATCH (a:Person)-[:TELEPORTED_TO]->(b:Person) RETURN a")))
            .Should().Throw<CypherValidationException>();
    }

    [Fact]
    public async Task AiStubGeneratesValidatesExecutes()
    {
        var service = new AiCypherService(
            new StubAiCypherGenerator(
                "MATCH (p:Person)-[:PARENT_OF]->(c:Person) WHERE p.name CONTAINS 'Grandmother' RETURN c.name AS child",
                "Children of the grandmother."),
            new CypherExecutor(SampleGraph()));
        var answer = await service.AskAsync("Who are Synthetic Grandmother's children?");
        answer.Explanation.Should().Contain("grandmother");
        answer.Result!.Rows.Should().ContainSingle().Which["child"].Should().Be("Synthetic Father");
    }

    [Fact]
    public async Task AiWriteQueryNeverExecutes()
    {
        var service = new AiCypherService(
            new StubAiCypherGenerator("MATCH (p:Person) DELETE p RETURN p"),
            new CypherExecutor(SampleGraph()));
        var act = async () => await service.AskAsync("delete everyone");
        await act.Should().ThrowAsync<CypherValidationException>();
    }

    [Fact]
    public void PromptCarriesSchemaAndReadOnlyRules()
    {
        var prompt = AiCypherGenerator.BuildPrompt("ancestors of project author?");
        prompt.Should().Contain("PARENT_OF").And.Contain("Never CREATE")
            .And.Contain("ancestors of project author?");
        var parsed = AiCypherGenerator.ParseResponse(
            "CYPHER: MATCH (p:Person) RETURN p.name AS name\nEXPLANATION: All people.");
        parsed.Cypher.Should().StartWith("MATCH");
        parsed.Explanation.Should().Be("All people.");
    }
}
