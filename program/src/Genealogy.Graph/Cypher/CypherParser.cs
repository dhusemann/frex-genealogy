namespace Genealogy.Graph.Cypher;

public sealed class CypherParseException(string message) : Exception(message);
public sealed class CypherValidationException(string message) : Exception(message);

public enum EdgeDirection { Out, In, Undirected }

public sealed record NodePattern(
    string? Variable,
    string? Label,
    IReadOnlyDictionary<string, object?> Properties);

public sealed record RelationshipPattern(
    string? Variable,
    string? Type,
    EdgeDirection Direction,
    int MinLength,
    int MaxLength,
    IReadOnlyDictionary<string, object?> Properties);

public sealed record PathPattern(
    NodePattern Start,
    IReadOnlyList<(RelationshipPattern Relationship, NodePattern Node)> Steps);

public sealed record WhereCondition(string Variable, string Property, string Operator, object? Value);

public sealed record ReturnItem(string Variable, string? Property, string Alias);

public sealed record CypherQuery(
    IReadOnlyList<PathPattern> Patterns,
    IReadOnlyList<WhereCondition> Where,
    IReadOnlyList<ReturnItem> Return,
    bool Distinct,
    int? Limit);

/// <summary>
/// Read-only Cypher subset parser:
///   MATCH pattern [, pattern] [WHERE var.prop op literal [AND ...]]
///   RETURN [DISTINCT] var[.prop] [AS alias] [, ...] [LIMIT n]
/// Node: (var:Label {prop: literal})   Relationship:
///   -[:TYPE]-&gt;  &lt;-[:TYPE]-  -[:TYPE]-  with optional *min..max.
/// Write clauses (CREATE/DELETE/SET/MERGE/REMOVE/DETACH/DROP/CALL/LOAD)
/// are rejected wherever they appear outside string literals.
/// </summary>
public static class CypherParser
{
    private static readonly HashSet<string> WriteKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "CREATE", "DELETE", "SET", "MERGE", "REMOVE", "DETACH", "DROP",
        "CALL", "LOAD", "FOREACH", "GRANT", "REVOKE", "DENY",
    };

    public static CypherQuery Parse(string cypher)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cypher);
        var tokens = Tokenize(cypher);
        foreach (var token in tokens)
        {
            if (token.Kind == TokenKind.Word && WriteKeywords.Contains(token.Text))
            {
                throw new CypherValidationException(
                    $"Read-only Cypher: '{token.Text.ToUpperInvariant()}' is not allowed.");
            }
        }

        return new Parser(tokens).ParseQuery();
    }

    private enum TokenKind { Word, String, Number, Symbol, End }
    private sealed record Token(TokenKind Kind, string Text);

    private static List<Token> Tokenize(string text)
    {
        var tokens = new List<Token>();
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (char.IsWhiteSpace(c)) { i++; continue; }
            if (c is '\'' or '"')
            {
                var quote = c;
                var start = ++i;
                while (i < text.Length && text[i] != quote)
                {
                    if (text[i] == '\\') { i++; }
                    i++;
                }

                if (i >= text.Length) { throw new CypherParseException("Unterminated string literal."); }
                tokens.Add(new Token(TokenKind.String,
                    text[start..i].Replace("\\'", "'", StringComparison.Ordinal)
                                 .Replace("\\\"", "\"", StringComparison.Ordinal)
                                 .Replace("\\\\", "\\", StringComparison.Ordinal)));
                i++;
                continue;
            }

            if (char.IsDigit(c) || (c == '-' && i + 1 < text.Length && char.IsDigit(text[i + 1])
                    && tokens.Count > 0 && tokens[^1].Text is ":" or "=" or "<" or ">" or "<=" or ">=" or "<>" or ","))
            {
                var start = i;
                if (text[i] == '-') { i++; }
                while (i < text.Length && (char.IsDigit(text[i]) || text[i] == '.')
                       && !(text[i] == '.' && i + 1 < text.Length && text[i + 1] == '.'))
                {
                    i++;
                }

                tokens.Add(new Token(TokenKind.Number, text[start..i]));
                continue;
            }

            if (char.IsLetter(c) || c == '_')
            {
                var start = i;
                while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '_')) { i++; }
                tokens.Add(new Token(TokenKind.Word, text[start..i]));
                continue;
            }

            var two = i + 1 < text.Length ? text[i..(i + 2)] : "";
            if (two is "<=" or ">=" or "<>" or "!=" or ".." or "->" or "<-")
            {
                tokens.Add(new Token(TokenKind.Symbol, two));
                i += 2;
                continue;
            }

            if ("()[]{}:,.=<>-*".Contains(c, StringComparison.Ordinal))
            {
                tokens.Add(new Token(TokenKind.Symbol, c.ToString()));
                i++;
                continue;
            }

            throw new CypherParseException($"Unexpected character '{c}' at position {i}.");
        }

        tokens.Add(new Token(TokenKind.End, ""));
        return tokens;
    }

    private sealed class Parser(List<Token> tokens)
    {
        private int _pos;
        private Token Current => tokens[_pos];
        private Token Next() => tokens[_pos++];
        private bool IsWord(string word) =>
            Current.Kind == TokenKind.Word && string.Equals(Current.Text, word, StringComparison.OrdinalIgnoreCase);
        private bool EatWord(string word) { if (!IsWord(word)) { return false; } _pos++; return true; }
        private bool EatSymbol(string symbol)
        {
            if (Current.Kind != TokenKind.Symbol || Current.Text != symbol) { return false; }
            _pos++;
            return true;
        }

        private void ExpectSymbol(string symbol)
        {
            if (!EatSymbol(symbol)) { throw new CypherParseException($"Expected '{symbol}', found '{Current.Text}'."); }
        }

        private string ExpectWord(string what)
        {
            if (Current.Kind != TokenKind.Word) { throw new CypherParseException($"Expected {what}, found '{Current.Text}'."); }
            return Next().Text;
        }

        public CypherQuery ParseQuery()
        {
            if (!EatWord("MATCH"))
            {
                throw new CypherParseException("Query must start with MATCH (read-only subset).");
            }

            var patterns = new List<PathPattern> { ParsePattern() };
            while (EatSymbol(",")) { patterns.Add(ParsePattern()); }

            var where = new List<WhereCondition>();
            if (EatWord("WHERE"))
            {
                where.Add(ParseCondition());
                while (EatWord("AND")) { where.Add(ParseCondition()); }
            }

            if (!EatWord("RETURN")) { throw new CypherParseException("Expected RETURN."); }
            var distinct = EatWord("DISTINCT");
            var returns = new List<ReturnItem> { ParseReturnItem() };
            while (EatSymbol(",")) { returns.Add(ParseReturnItem()); }

            int? limit = null;
            if (EatWord("LIMIT"))
            {
                if (Current.Kind != TokenKind.Number
                    || !int.TryParse(Current.Text, System.Globalization.CultureInfo.InvariantCulture, out var n)
                    || n < 0)
                {
                    throw new CypherParseException("LIMIT needs a non-negative integer.");
                }

                limit = n;
                _pos++;
            }

            EatSymbol(";");
            if (Current.Kind != TokenKind.End)
            {
                throw new CypherParseException($"Unexpected trailing text '{Current.Text}'.");
            }

            return new CypherQuery(patterns, where, returns, distinct, limit);
        }

        private PathPattern ParsePattern()
        {
            var start = ParseNode();
            var steps = new List<(RelationshipPattern, NodePattern)>();
            while (Current.Text is "-" or "<-")
            {
                var relationship = ParseRelationship();
                steps.Add((relationship, ParseNode()));
            }

            return new PathPattern(start, steps);
        }

        private NodePattern ParseNode()
        {
            ExpectSymbol("(");
            string? variable = null;
            string? label = null;
            if (Current.Kind == TokenKind.Word) { variable = Next().Text; }
            if (EatSymbol(":")) { label = ExpectWord("label"); }
            var properties = Current.Text == "{" ? ParseProperties() : EmptyProperties;
            ExpectSymbol(")");
            return new NodePattern(variable, label, properties);
        }

        private RelationshipPattern ParseRelationship()
        {
            var direction = EdgeDirection.Undirected;
            if (EatSymbol("<-")) { direction = EdgeDirection.In; }
            else { ExpectSymbol("-"); }

            ExpectSymbol("[");
            string? variable = null;
            string? type = null;
            if (Current.Kind == TokenKind.Word) { variable = Next().Text; }
            if (EatSymbol(":"))
            {
                type = ExpectWord("relationship type").ToUpperInvariant();
                while (EatSymbol("|")) { ExpectWord("relationship type"); } // first type only, documented
            }

            var min = 1;
            var max = 1;
            if (EatSymbol("*"))
            {
                min = ParseLengthBound(1);
                if (EatSymbol("..")) { max = ParseLengthBound(10); }
                else { max = min; }
            }

            var properties = Current.Text == "{" ? ParseProperties() : EmptyProperties;
            ExpectSymbol("]");

            if (EatSymbol("->"))
            {
                if (direction == EdgeDirection.In) { throw new CypherParseException("Relationship cannot point both ways."); }
                direction = EdgeDirection.Out;
            }
            else
            {
                ExpectSymbol("-");
            }

            if (min > max) { throw new CypherParseException("Variable-length range min exceeds max."); }
            return new RelationshipPattern(variable, type, direction, min, max, properties);
        }

        private int ParseLengthBound(int fallback)
        {
            if (Current.Kind != TokenKind.Number) { return fallback; }
            var value = int.Parse(Current.Text, System.Globalization.CultureInfo.InvariantCulture);
            _pos++;
            return value;
        }

        private static readonly IReadOnlyDictionary<string, object?> EmptyProperties =
            new Dictionary<string, object?>();

        private Dictionary<string, object?> ParseProperties()
        {
            ExpectSymbol("{");
            var properties = new Dictionary<string, object?>(StringComparer.Ordinal);
            if (!EatSymbol("}"))
            {
                do
                {
                    var name = ExpectWord("property name");
                    ExpectSymbol(":");
                    properties[name] = ParseLiteral();
                }
                while (EatSymbol(","));
                ExpectSymbol("}");
            }

            return properties;
        }

        private object? ParseLiteral()
        {
            var token = Next();
            return token.Kind switch
            {
                TokenKind.String => token.Text,
                TokenKind.Number when token.Text.Contains('.', StringComparison.Ordinal) =>
                    double.Parse(token.Text, System.Globalization.CultureInfo.InvariantCulture),
                TokenKind.Number => long.Parse(token.Text, System.Globalization.CultureInfo.InvariantCulture),
                TokenKind.Word when string.Equals(token.Text, "true", StringComparison.OrdinalIgnoreCase) => true,
                TokenKind.Word when string.Equals(token.Text, "false", StringComparison.OrdinalIgnoreCase) => false,
                TokenKind.Word when string.Equals(token.Text, "null", StringComparison.OrdinalIgnoreCase) => null,
                _ => throw new CypherParseException($"Expected literal, found '{token.Text}'."),
            };
        }

        private WhereCondition ParseCondition()
        {
            var variable = ExpectWord("variable");
            ExpectSymbol(".");
            var property = ExpectWord("property");
            string op;
            if (EatWord("CONTAINS")) { op = "CONTAINS"; }
            else if (EatWord("STARTS")) { if (!EatWord("WITH")) { throw new CypherParseException("Expected WITH after STARTS."); } op = "STARTS WITH"; }
            else if (EatWord("ENDS")) { if (!EatWord("WITH")) { throw new CypherParseException("Expected WITH after ENDS."); } op = "ENDS WITH"; }
            else if (Current.Kind == TokenKind.Symbol && Current.Text is "=" or "<>" or "!=" or "<" or "<=" or ">" or ">=")
            {
                op = Next().Text;
            }
            else
            {
                throw new CypherParseException($"Expected comparison operator, found '{Current.Text}'.");
            }

            return new WhereCondition(variable, property, op, ParseLiteral());
        }

        private ReturnItem ParseReturnItem()
        {
            var variable = ExpectWord("return variable");
            string? property = null;
            if (EatSymbol(".")) { property = ExpectWord("return property"); }
            var alias = property is null ? variable : $"{variable}.{property}";
            if (EatWord("AS")) { alias = ExpectWord("alias"); }
            return new ReturnItem(variable, property, alias);
        }
    }
}

/// <summary>Safety/whitelist validation, run on every query — AI-generated included.</summary>
public static class CypherValidator
{
    public const int MaxPathLength = 10;
    public const int MaxLimit = 1000;

    public static void Validate(CypherQuery query)
    {
        var bound = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pattern in query.Patterns)
        {
            ValidateNode(pattern.Start, bound);
            foreach (var (relationship, node) in pattern.Steps)
            {
                if (relationship.Type is not null && !CypherSchema.EdgeTypes.Contains(relationship.Type))
                {
                    throw new CypherValidationException(
                        $"Unknown relationship type '{relationship.Type}'. Allowed: {string.Join(", ", CypherSchema.EdgeTypes)}.");
                }

                if (relationship.MaxLength > MaxPathLength)
                {
                    throw new CypherValidationException($"Variable-length path max {MaxPathLength} hops.");
                }

                if (relationship.Variable is not null) { bound.Add(relationship.Variable); }
                ValidateNode(node, bound);
            }
        }

        foreach (var condition in query.Where)
        {
            if (!bound.Contains(condition.Variable))
            {
                throw new CypherValidationException($"WHERE uses unbound variable '{condition.Variable}'.");
            }
        }

        foreach (var item in query.Return)
        {
            if (!bound.Contains(item.Variable))
            {
                throw new CypherValidationException($"RETURN uses unbound variable '{item.Variable}'.");
            }
        }

        if (query.Limit is > MaxLimit)
        {
            throw new CypherValidationException($"LIMIT max {MaxLimit}.");
        }
    }

    private static void ValidateNode(NodePattern node, HashSet<string> bound)
    {
        if (node.Label is not null && !CypherSchema.Labels.Contains(node.Label))
        {
            throw new CypherValidationException(
                $"Unknown label '{node.Label}'. Allowed: {string.Join(", ", CypherSchema.Labels)}.");
        }

        if (node.Variable is not null) { bound.Add(node.Variable); }
    }

    /// <summary>Plain-language explanation of what a validated query does.</summary>
    public static string Explain(CypherQuery query)
    {
        var parts = new List<string>();
        foreach (var pattern in query.Patterns)
        {
            var text = DescribeNode(pattern.Start);
            foreach (var (relationship, node) in pattern.Steps)
            {
                var hops = relationship.MaxLength > 1 || relationship.MinLength != 1
                    ? $" {relationship.MinLength}..{relationship.MaxLength} hops"
                    : "";
                var arrow = relationship.Direction switch
                {
                    EdgeDirection.Out => $"-[{relationship.Type ?? "any"}{hops}]->",
                    EdgeDirection.In => $"<-[{relationship.Type ?? "any"}{hops}]-",
                    _ => $"-[{relationship.Type ?? "any"}{hops}]-",
                };
                text += $" {arrow} {DescribeNode(node)}";
            }

            parts.Add("Match " + text);
        }

        foreach (var condition in query.Where)
        {
            parts.Add($"where {condition.Variable}.{condition.Property} {condition.Operator} {Format(condition.Value)}");
        }

        parts.Add("return " + string.Join(", ", query.Return.Select(r => r.Alias))
            + (query.Distinct ? " (distinct)" : "")
            + (query.Limit is { } limit ? $", at most {limit} rows" : ""));
        return string.Join("; ", parts) + ". Read-only: nothing is changed.";
    }

    private static string DescribeNode(NodePattern node) =>
        $"({node.Variable ?? ""}{(node.Label is null ? "" : ":" + node.Label)})";

    private static string Format(object? value) => value switch
    {
        null => "null",
        string s => $"'{s}'",
        _ => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? "",
    };
}
