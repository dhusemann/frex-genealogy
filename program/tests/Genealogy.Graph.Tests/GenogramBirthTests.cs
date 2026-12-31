using FluentAssertions;
using Genealogy.Graph;
using Genealogy.Graph.Cypher;
using Genealogy.Graph.Genogram;
using Genealogy.Graph.Nodes;
using Xunit;

namespace Genealogy.Graph.Tests;

public class GenogramBirthTests
{
    private static NodeId N(int v) => new(v);

    [Fact]
    public void SingleTwinTripletLabels()
    {
        BirthEvent.Single(N(100), N(1)).Label.Should().Be("Single birth");
        BirthEvent.Identical(N(100), N(1), N(2)).Label.Should().Contain("identical (monozygotic)");
        BirthEvent.Fraternal(N(100), N(1), N(2)).Label.Should().Be("Twins — fraternal (dizygotic)");
        BirthEvent.Fraternal(N(100), N(1), N(2), N(3)).Multiplicity.Should().Be(BirthMultiplicity.Triplet);
        BirthEvent.UnknownZygosity(N(100), N(1), N(2), N(3), N(4)).Label.Should().Contain("zygosity unknown");
    }

    [Fact]
    public void MixedTripletsTwoIdenticalPlusOne()
    {
        var birth = new BirthEvent(N(100), [N(1), N(2), N(3)],
            [new ZygoteGroup([N(1), N(2)]), new ZygoteGroup([N(3)])]);
        birth.Zygosity.Should().Be(Zygosity.Mixed);
        birth.Label.Should().Be("Triplets — mixed: 2 identical + 1 fraternal");
        birth.IsValid.Should().BeTrue();
        ZygosityDna.ExpectedSharedPercent(birth, N(1), N(2)).Should().Be(100.0);
        ZygosityDna.ExpectedSharedPercent(birth, N(1), N(3)).Should().Be(50.0);
    }

    [Fact]
    public void InvalidPartitionsRejected()
    {
        // Child in two groups.
        new BirthEvent(N(100), [N(1), N(2), N(3)],
            [new ZygoteGroup([N(1), N(2)]), new ZygoteGroup([N(2), N(3)])])
            .IsValid.Should().BeFalse();
        // Missing child.
        new BirthEvent(N(100), [N(1), N(2), N(3)],
            [new ZygoteGroup([N(1), N(2)])])
            .Validate().Should().Contain(i => i.Contains("partition"));
        // Duplicate child, empty birth.
        BirthEvent.Identical(N(100), N(1), N(1)).IsValid.Should().BeFalse();
        new BirthEvent(N(100), [], []).IsValid.Should().BeFalse();
        // Unknown zygosity is valid (unrecorded, not invalid).
        BirthEvent.UnknownZygosity(N(100), N(1), N(2)).IsValid.Should().BeTrue();
    }

    [Fact]
    public void GenogramLayoutIdenticalBarVsFraternalV()
    {
        var birth = new BirthEvent(N(100), [N(1), N(2), N(3)],
            [new ZygoteGroup([N(1), N(2)]), new ZygoteGroup([N(3)])]);
        var layout = GenogramSymbols.Layout(birth,
            id => id.Value == 1 ? Sex.Male : Sex.Female);
        layout[0].Shape.Should().Be(GenogramShape.Square);
        layout[1].Shape.Should().Be(GenogramShape.Circle);
        layout[0].Connector.Should().Be(BirthConnectorStyle.IdenticalBar);
        layout[1].IdenticalGroupIndex.Should().Be(layout[0].IdenticalGroupIndex);
        layout[2].Connector.Should().Be(BirthConnectorStyle.FraternalV);
        layout[2].IdenticalGroupIndex.Should().BeNull();
        GenogramSymbols.Layout(BirthEvent.Single(N(100), N(1)), _ => Sex.Unknown)
            .Single().Connector.Should().Be(BirthConnectorStyle.SingleVertical);
    }

    [Fact]
    public void DnaImplicationsAndDuplicateWarning()
    {
        var twins = BirthEvent.Identical(N(100), N(1), N(2));
        ZygosityDna.AreIdentical(twins, N(1), N(2)).Should().BeTrue();
        ZygosityDna.DuplicateKitWarning(twins, N(1), N(2)).Should().Contain("Do not merge");
        ZygosityDna.ReconstructedTransferWeight(twins, N(1), N(2)).Should().Be(1.0);

        var fraternal = BirthEvent.Fraternal(N(100), N(1), N(2));
        ZygosityDna.DuplicateKitWarning(fraternal, N(1), N(2)).Should().BeNull();
        ZygosityDna.ReconstructedTransferWeight(fraternal, N(1), N(2)).Should().Be(0.5);

        var unknown = BirthEvent.UnknownZygosity(N(100), N(1), N(2));
        ZygosityDna.ExpectedSharedPercent(unknown, N(1), N(2)).Should().BeNull();
        ZygosityDna.ExpectedSharedPercent(twins, N(1), N(99)).Should().BeNull();
    }

    [Fact]
    public void MultipleBirthAlwaysBadgedEvenZygosityUnknownPersonCardsDefault()
    {
        var unknown = BirthEvent.UnknownZygosity(N(100), N(1), N(2));
        var layout = GenogramSymbols.Layout(unknown, _ => Sex.Female);
        layout.Should().AllSatisfy(l =>
        {
            l.Badge.Should().NotBeNull();
            l.Badge!.Name.Should().Be("multiple-birth-zygosity-unknown");
        });
        // Default mode is person cards; shapes are optional toggle only.
        ((TreeDisplayMode)0).Should().Be(TreeDisplayMode.PersonCards);
    }

    [Fact]
    public void OneBirthEventPerChildUnknownParentAllowed()
    {
        // FREX §8.4: same record both sides; absent parent = unknown.
        var mother = Guid.NewGuid();
        var twinA = Guid.NewGuid();
        var twinB = Guid.NewGuid();
        GenogramPerson P(Guid id) => new(id, "Synthetic", GenogramGender.Unknown);
        var doc = new GenogramDocument(
            [P(mother), P(twinA), P(twinB)], [], [],
            BirthEvents: [new GenogramBirthEvent(Guid.NewGuid(), [twinA, twinB],
                Zygosity.Unknown, ParentIds: [mother])]);
        doc.Validate().Should().BeEmpty();

        // Same child in a second birth event is a conflict.
        var dup = doc with
        {
            BirthEvents =
            [
                new GenogramBirthEvent(Guid.NewGuid(), [twinA, twinB]),
                new GenogramBirthEvent(Guid.NewGuid(), [twinA]),
            ],
        };
        dup.Validate().Should().Contain(i => i.Contains("exactly one"));

        // Parent listed as own child is invalid in both models.
        new GenogramDocument([P(mother)], [], [],
                BirthEvents: [new GenogramBirthEvent(Guid.NewGuid(), [mother],
                    ParentIds: [mother])])
            .Validate().Should().Contain(i => i.Contains("own child"));
        new BirthEvent(N(100), [N(1)], [], ParentIds: [N(1)])
            .Validate().Should().Contain(i => i.Contains("own child"));
        // No parents at all is valid: both unknown.
        BirthEvent.Single(N(100), N(1)).IsValid.Should().BeTrue();
    }

    [Fact]
    public void CypherBirthEventSiblings()
    {
        var graph = new CypherGraph();
        graph.AddNode("1", "Person", ("name", "Twin A"));
        graph.AddNode("2", "Person", ("name", "Twin B"));
        graph.AddNode("3", "Person", ("name", "Triplet C"));
        graph.AddBirthEvent(new BirthEvent(N(100), [N(1), N(2), N(3)],
            [new ZygoteGroup([N(1), N(2)]), new ZygoteGroup([N(3)])]));

        var executor = new CypherExecutor(graph);
        executor.Execute(
                "MATCH (p:Person)-[:BORN_IN]->(b:BirthEvent) WHERE b.zygosity = 'Mixed' RETURN p.name AS name")
            .Rows.Should().HaveCount(3);
        executor.Execute(
                "MATCH (p:Person)-[r:BORN_IN]->(b:BirthEvent) WHERE r.identicalGroup = 0 RETURN p.name AS name")
            .Rows.Select(r => r["name"]).Should().BeEquivalentTo(["Twin A", "Twin B"]);
    }
}
