namespace Genealogy.Graph.Cypher;

/// <summary>What an AI generator returns: Cypher plus its own explanation.</summary>
public sealed record AiGeneratedCypher(string Cypher, string? Explanation);

/// <summary>
/// AI layer contract: natural-language question in, Cypher out.
/// Implementations must never execute anything; AiCypherService validates
/// (parse + read-only + label/type whitelist) before any execution.
/// </summary>
public interface IAiCypherGenerator
{
    Task<AiGeneratedCypher> GenerateAsync(string question, CancellationToken cancellationToken = default);
}

/// <summary>
/// Pluggable text-completion provider (any LLM API). The API key, if the
/// provider needs one, comes from the provider's own configuration /
/// environment variable at runtime — never hardcoded in this program.
/// </summary>
public interface IAiTextProvider
{
    Task<string> CompleteAsync(string prompt, CancellationToken cancellationToken = default);
}

/// <summary>Prompt construction + response parsing for an IAiTextProvider.</summary>
public sealed class AiCypherGenerator(IAiTextProvider provider) : IAiCypherGenerator
{
    public static string BuildPrompt(string question) => $"""
        You generate read-only Cypher for a genealogy/DNA graph database.
        Schema:
        {CypherSchema.Description}
        Rules:
        - Output exactly two lines: "CYPHER: <one query>" then "EXPLANATION: <one plain sentence>".
        - Only MATCH ... [WHERE ...] RETURN ... [LIMIT n]. Never CREATE, DELETE,
          SET, MERGE, REMOVE, DETACH, DROP, CALL or LOAD.
        - Labels only: Person, Kit, Event, Segment, BirthEvent, Proposal, Cluster, Manager.
        - Relationship types only: PARENT_OF, SPOUSE, WITNESS,
          SEGMENT_PASSES_THROUGH, MATCH_TO, BORN_IN, PROPOSED_PARENT_OF,
          PROPOSED_SPOUSE, IN_CLUSTER, PLACEMENT_FOR, TESTED_BY,
          HAS_RECONSTRUCTED_KIT, MANAGES.
        - Manager != owner: (Manager)-[:MANAGES]->(Kit) with permission property Controlled/NotesOnly/ViewOnly.
        - Multi-kit: one Person may have several (Person)-[:TESTED_BY]->(Kit)
          edges across services; kits are GUID-keyed, never merged by name.
          Filter k.isPrimary = true for the primary kit.
        - Proposals are hypothetical: Placed is not Accepted; never present
          a proposal or PROPOSED_* edge as a proven relationship.
        - Variable-length paths like [:PARENT_OF*1..5] for ancestors/descendants.
        - Reconstructed kits are virtual: reconstructed=true, tested=false.
        Question: {question}
        """;

    public async Task<AiGeneratedCypher> GenerateAsync(
        string question, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(question);
        var response = await provider.CompleteAsync(BuildPrompt(question), cancellationToken)
            .ConfigureAwait(false);
        return ParseResponse(response);
    }

    public static AiGeneratedCypher ParseResponse(string response)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(response);
        string? cypher = null;
        string? explanation = null;
        foreach (var rawLine in response.Split('\n'))
        {
            var line = rawLine.Trim().Trim('`');
            if (line.StartsWith("CYPHER:", StringComparison.OrdinalIgnoreCase))
            {
                cypher = line["CYPHER:".Length..].Trim();
            }
            else if (line.StartsWith("EXPLANATION:", StringComparison.OrdinalIgnoreCase))
            {
                explanation = line["EXPLANATION:".Length..].Trim();
            }
        }

        // Fallback: whole response is the query (strip code fences).
        cypher ??= response.Replace("```cypher", "", StringComparison.OrdinalIgnoreCase)
                           .Replace("```", "", StringComparison.Ordinal).Trim();
        if (string.IsNullOrWhiteSpace(cypher))
        {
            throw new CypherValidationException("AI provider returned no Cypher query.");
        }

        return new AiGeneratedCypher(cypher, explanation);
    }
}

/// <summary>Deterministic stub for tests and offline demos; no network, no key.</summary>
public sealed class StubAiCypherGenerator(Func<string, AiGeneratedCypher> respond) : IAiCypherGenerator
{
    public StubAiCypherGenerator(string cypher, string? explanation = null)
        : this(_ => new AiGeneratedCypher(cypher, explanation)) { }

    public Task<AiGeneratedCypher> GenerateAsync(
        string question, CancellationToken cancellationToken = default) =>
        Task.FromResult(respond(question));
}

public sealed record AiCypherAnswer(
    string Question,
    string Cypher,
    string Explanation,
    CypherResult? Result);

/// <summary>
/// Ask in plain language: AI generates Cypher, this service validates it
/// (parse, read-only, whitelist, caps) and only then executes. Invalid or
/// write queries are rejected and never run.
/// </summary>
public sealed class AiCypherService(IAiCypherGenerator generator, CypherExecutor executor)
{
    /// <summary>Generate + validate + explain, without executing (UI preview/approval).</summary>
    public async Task<AiCypherAnswer> GenerateOnlyAsync(
        string question, CancellationToken cancellationToken = default)
    {
        var generated = await generator.GenerateAsync(question, cancellationToken).ConfigureAwait(false);
        var query = CypherParser.Parse(generated.Cypher); // rejects write keywords
        CypherValidator.Validate(query);                  // labels/types/caps
        var explanation = string.IsNullOrWhiteSpace(generated.Explanation)
            ? CypherValidator.Explain(query)
            : $"{generated.Explanation} ({CypherValidator.Explain(query)})";
        return new AiCypherAnswer(question, generated.Cypher, explanation, null);
    }

    public async Task<AiCypherAnswer> AskAsync(
        string question, CancellationToken cancellationToken = default)
    {
        var preview = await GenerateOnlyAsync(question, cancellationToken).ConfigureAwait(false);
        var result = executor.Execute(preview.Cypher);
        return preview with { Result = result };
    }
}
