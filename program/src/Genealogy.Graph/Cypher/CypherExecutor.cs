namespace Genealogy.Graph.Cypher;

public sealed record CypherResult(
    IReadOnlyList<string> Columns,
    IReadOnlyList<IReadOnlyDictionary<string, object?>> Rows);

/// <summary>Executes the read-only Cypher subset over a CypherGraph.</summary>
public sealed class CypherExecutor(CypherGraph graph)
{
    // Binding value: CypherNode, CypherEdge, or IReadOnlyList<CypherEdge> (variable-length).
    private sealed class Binding : Dictionary<string, object>
    {
        public Binding() : base(StringComparer.Ordinal) { }
        public Binding(Binding other) : base(other, StringComparer.Ordinal) { }
    }

    public CypherResult Execute(string cypher) => Execute(CypherParser.Parse(cypher));

    public CypherResult Execute(CypherQuery query)
    {
        CypherValidator.Validate(query);
        var bindings = new List<Binding> { new() };
        foreach (var pattern in query.Patterns)
        {
            var next = new List<Binding>();
            foreach (var binding in bindings)
            {
                MatchPattern(pattern, 0, null, binding, next, new HashSet<string>(StringComparer.Ordinal));
            }

            bindings = next;
        }

        var rows = new List<IReadOnlyDictionary<string, object?>>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var binding in bindings)
        {
            if (!query.Where.All(condition => Matches(binding, condition))) { continue; }
            var row = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (var item in query.Return)
            {
                row[item.Alias] = Project(binding[item.Variable], item.Property);
            }

            if (query.Distinct && !seen.Add(string.Join("\u001f",
                    row.Values.Select(v => Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) ?? "null"))))
            {
                continue;
            }

            rows.Add(row);
            if (query.Limit is { } limit && rows.Count >= limit) { break; }
            if (rows.Count >= CypherValidator.MaxLimit) { break; }
        }

        return new CypherResult(query.Return.Select(r => r.Alias).ToList(), rows);
    }

    private void MatchPattern(PathPattern pattern, int step, CypherNode? current,
        Binding binding, List<Binding> results, HashSet<string> visitedNodeIds)
    {
        if (step == 0)
        {
            foreach (var node in Candidates(pattern.Start, binding))
            {
                var next = Bind(binding, pattern.Start.Variable, node);
                if (next is null) { continue; }
                visitedNodeIds.Add(node.Id);
                MatchPattern(pattern, 1, node, next, results, visitedNodeIds);
                visitedNodeIds.Remove(node.Id);
            }

            return;
        }

        if (step > pattern.Steps.Count)
        {
            results.Add(binding);
            return;
        }

        var (relationship, nodePattern) = pattern.Steps[step - 1];
        foreach (var (endNode, edges) in Traverse(current!, relationship, visitedNodeIds))
        {
            if (!NodeMatches(endNode, nodePattern)) { continue; }
            var next = Bind(binding, nodePattern.Variable, endNode);
            if (next is null) { continue; }
            if (relationship.Variable is not null)
            {
                object value = edges.Count == 1 && relationship.MaxLength == 1 ? edges[0] : edges;
                next = Bind(next, relationship.Variable, value);
                if (next is null) { continue; }
            }

            var added = edges.SelectMany(e => new[] { e.FromId, e.ToId })
                .Where(id => id != current!.Id && visitedNodeIds.Add(id)).ToList();
            MatchPattern(pattern, step + 1, endNode, next, results, visitedNodeIds);
            foreach (var id in added) { visitedNodeIds.Remove(id); }
        }
    }

    private IEnumerable<CypherNode> Candidates(NodePattern pattern, Binding binding)
    {
        if (pattern.Variable is not null && binding.TryGetValue(pattern.Variable, out var bound)
            && bound is CypherNode boundNode)
        {
            if (NodeMatches(boundNode, pattern)) { yield return boundNode; }
            yield break;
        }

        foreach (var node in graph.Nodes)
        {
            if (NodeMatches(node, pattern)) { yield return node; }
        }
    }

    private static bool NodeMatches(CypherNode node, NodePattern pattern) =>
        (pattern.Label is null || node.Label == pattern.Label)
        && pattern.Properties.All(p => ValuesEqual(node.Property(p.Key), p.Value));

    private IEnumerable<(CypherNode End, List<CypherEdge> Edges)> Traverse(
        CypherNode start, RelationshipPattern relationship, HashSet<string> visitedNodeIds)
    {
        // DFS over hops; no node repeated within one path (except start excluded by visited).
        var stack = new Stack<(CypherNode Node, List<CypherEdge> Path, HashSet<string> Seen)>();
        stack.Push((start, [], new HashSet<string>(visitedNodeIds, StringComparer.Ordinal)));
        while (stack.Count > 0)
        {
            var (node, path, seen) = stack.Pop();
            if (path.Count >= relationship.MinLength && path.Count > 0)
            {
                yield return (node, path);
            }

            if (path.Count >= relationship.MaxLength) { continue; }
            foreach (var edge in graph.Edges)
            {
                if (relationship.Type is not null && edge.Type != relationship.Type) { continue; }
                if (!relationship.Properties.All(p => ValuesEqual(edge.Property(p.Key), p.Value))) { continue; }
                string? nextId = relationship.Direction switch
                {
                    EdgeDirection.Out when edge.FromId == node.Id => edge.ToId,
                    EdgeDirection.In when edge.ToId == node.Id => edge.FromId,
                    EdgeDirection.Undirected when edge.FromId == node.Id => edge.ToId,
                    EdgeDirection.Undirected when edge.ToId == node.Id => edge.FromId,
                    _ => null,
                };
                if (nextId is null || seen.Contains(nextId)) { continue; }
                var nextNode = graph.Node(nextId);
                if (nextNode is null) { continue; }
                var nextSeen = new HashSet<string>(seen, StringComparer.Ordinal) { nextId };
                stack.Push((nextNode, [.. path, edge], nextSeen));
            }
        }
    }

    private static Binding? Bind(Binding binding, string? variable, object value)
    {
        if (variable is null) { return binding; }
        if (binding.TryGetValue(variable, out var existing))
        {
            var same = (existing, value) switch
            {
                (CypherNode a, CypherNode b) => a.Id == b.Id,
                (CypherEdge a, CypherEdge b) => a.Id == b.Id,
                _ => Equals(existing, value),
            };
            return same ? binding : null;
        }

        return new Binding(binding) { [variable] = value };
    }

    private static bool Matches(Binding binding, WhereCondition condition)
    {
        var actual = Project(binding[condition.Variable], condition.Property);
        return condition.Operator switch
        {
            "=" => ValuesEqual(actual, condition.Value),
            "<>" or "!=" => !ValuesEqual(actual, condition.Value),
            "CONTAINS" => actual is string a && condition.Value is string b
                && a.Contains(b, StringComparison.Ordinal),
            "STARTS WITH" => actual is string a && condition.Value is string b
                && a.StartsWith(b, StringComparison.Ordinal),
            "ENDS WITH" => actual is string a && condition.Value is string b
                && a.EndsWith(b, StringComparison.Ordinal),
            "<" => Compare(actual, condition.Value) is < 0,
            "<=" => Compare(actual, condition.Value) is <= 0,
            ">" => Compare(actual, condition.Value) is > 0,
            ">=" => Compare(actual, condition.Value) is >= 0,
            _ => false,
        };
    }

    private static object? Project(object bound, string? property) => bound switch
    {
        CypherNode node => property is null ? node : node.Property(property),
        CypherEdge edge => property is null ? edge : edge.Property(property),
        IReadOnlyList<CypherEdge> edges => property switch
        {
            null => edges,
            "length" => edges.Count,
            _ => null,
        },
        _ => null,
    };

    internal static bool ValuesEqual(object? a, object? b)
    {
        if (a is null || b is null) { return a is null && b is null; }
        if (IsNumber(a) && IsNumber(b)) { return ToDouble(a) == ToDouble(b); }
        return Equals(a, b);
    }

    private static int? Compare(object? a, object? b)
    {
        if (a is null || b is null) { return null; }
        if (IsNumber(a) && IsNumber(b)) { return ToDouble(a).CompareTo(ToDouble(b)); }
        if (a is string sa && b is string sb) { return string.CompareOrdinal(sa, sb); }
        return null;
    }

    private static bool IsNumber(object value) =>
        value is byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal;

    private static double ToDouble(object value) =>
        Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture);
}
