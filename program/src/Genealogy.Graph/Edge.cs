namespace Genealogy.Graph.Edges;

/// <summary>Parent-to-child pedigree link. Kind distinguishes biological
/// from adoptive/foster/step/legal-guardian (Family Historian-style);
/// a child may have several ParentOf edges of different kinds.
/// DNA passes through Biological only.</summary>
public sealed record ParentOf(
    EdgeId Id,
    NodeId ParentId,
    NodeId ChildId,
    RelationshipKind Kind = RelationshipKind.Unknown);

/// <summary>Partner/spouse link between two people.</summary>
public sealed record Spouse(EdgeId Id, NodeId PersonAId, NodeId PersonBId);

/// <summary>Person participating in an event in a role (TMG witness/role).
/// ParticipationEdge remains the stored form; this is its union case.</summary>
public sealed record Witness(EdgeId Id, NodeId PersonId, NodeId EventId, EventRole Role);

/// <summary>A DNA segment credited as passing through a person into their
/// reconstructed kit. SourceKitId is the tested kit the evidence came from;
/// reconstructed is never a tested kit.</summary>
public sealed record SegmentPassesThrough(
    EdgeId Id,
    NodeId PersonId,
    NodeId SourceKitId,
    string Chromosome,
    long StartPosition,
    long EndPosition,
    double Centimorgans);

/// <summary>DNA match between two kits/people.</summary>
public sealed record MatchTo(
    EdgeId Id,
    NodeId PersonAId,
    NodeId PersonBId,
    double SharedCentimorgans,
    int SegmentCount);

/// <summary>
/// C# 15 / .NET 11 union: an edge is exactly one of the closed case set.
/// Compiler enforces exhaustive switch handling; adding a case breaks
/// every switch that does not handle it.
/// Gotcha: default(Edge).Value is null, so handle the unset state first
/// (see EdgeDescribe.Describe).
/// </summary>
public union Edge(ParentOf, Spouse, Witness, SegmentPassesThrough, MatchTo);

public static class EdgeDescribe
{
    public static string Describe(Edge edge)
    {
        // default(Edge) holds null; it is not any case.
        if (edge.Value is null)
        {
            return "unset edge (default)";
        }

        // Exhaustive: no discard arm. A new Edge case is a compile error here.
        return edge switch
        {
            ParentOf p => $"parent {p.ParentId.Value} -> child {p.ChildId.Value} ({p.Kind})",
            Spouse s => $"spouse {s.PersonAId.Value} <-> {s.PersonBId.Value}",
            Witness w => $"witness person {w.PersonId.Value} role {w.Role} event {w.EventId.Value}",
            SegmentPassesThrough seg =>
                $"segment chr{seg.Chromosome}:{seg.StartPosition}-{seg.EndPosition} " +
                $"({seg.Centimorgans} cM) through person {seg.PersonId.Value} " +
                $"from kit {seg.SourceKitId.Value}",
            MatchTo m =>
                $"match {m.PersonAId.Value} <-> {m.PersonBId.Value} " +
                $"{m.SharedCentimorgans} cM / {m.SegmentCount} segments",
        };
    }

    public static EdgeId IdOf(Edge edge) => edge switch
    {
        ParentOf p => p.Id,
        Spouse s => s.Id,
        Witness w => w.Id,
        SegmentPassesThrough seg => seg.Id,
        MatchTo m => m.Id,
        null => throw new InvalidOperationException("default(Edge) has no id; check Value for null first."),
    };
}
