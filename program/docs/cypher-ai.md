# Cypher + AI layer

Read-only Cypher subset over the in-memory graph
(`src/Genealogy.Graph/Cypher/`), added 2026-12-28 per Project author:
supported as long as an AI layer in the program can generate it.

## Supported
```cypher
MATCH (p:Person)-[:PARENT_OF]->(c:Person)
WHERE p.name CONTAINS 'Hartwell'
RETURN c.name AS child
```
- Labels: Person, Kit, Event, Segment.
- Edge types: PARENT_OF, SPOUSE, WITNESS, SEGMENT_PASSES_THROUGH, MATCH_TO.
- Patterns: directed `<-[:TYPE]-`, `-[:TYPE]->`, undirected `-[:TYPE]-`,
  inline properties `{name: '...'}`, multiple comma patterns.
- Variable-length paths: `[:PARENT_OF*1..5]` (max 10 hops, no node repeated).
- WHERE: `= <> != < <= > >= CONTAINS STARTS WITH ENDS WITH`, AND only.
- RETURN [DISTINCT] var / var.prop [AS alias], LIMIT n (max 1000).
- Relationship variable returns the edge, or the edge list for
  variable-length (`r.length` = hop count).

## Read-only enforcement
CREATE / DELETE / SET / MERGE / REMOVE / DETACH / DROP / CALL / LOAD
(and FOREACH/GRANT/REVOKE/DENY) are rejected by the parser wherever they
appear outside string literals. CypherValidator additionally whitelists
labels/edge types, requires bound WHERE/RETURN variables, and caps
path length and LIMIT. Every query — hand-written or AI-generated —
goes through parse + validate before execution.

## AI layer
- `IAiCypherGenerator`: question -> Cypher + explanation. Never executes.
- `AiCypherGenerator(IAiTextProvider)`: prompt template carries the schema
  (CypherSchema.Description), read-only rules, label/type whitelist, and
  the reconstructed-kit rule; parses `CYPHER:` / `EXPLANATION:` response.
- `IAiTextProvider`: pluggable LLM completion. Any API key comes from the
  provider's own runtime configuration/environment — none hardcoded here.
- `StubAiCypherGenerator`: deterministic, for tests/offline demo.
- `AiCypherService.AskAsync(question)`: generate -> validate -> explain ->
  execute. `GenerateOnlyAsync` for UI preview/approval before running.
- Explanation combines the AI's sentence with a deterministic
  CypherValidator.Explain of the validated query.

## Not yet
- No live LLM provider wired (interface + stub only); no SQLite loader
  into CypherGraph yet; no ORDER BY / aggregation / OPTIONAL MATCH.
