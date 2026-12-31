# DNA-to-tree builder (blind, Working Tree — Match Only rules)

project author, 2026-12-28: build a tree from DNA data like the Working Tree test.

## Rules enforced in code
- **Blind**: engine input is observations only (kit GUID + kit name, cM,
  segments, service, shared matches). No existing-tree input exists, so it
  cannot pre-know a placement.
- **Kit names only**: proposed people are kit names, "Unknown connector",
  or "Unknown MRCA partner A/B". Identities are never invented.
- **GUID-keyed**: same name + different GUID = different kits, never merged.
- **Placed != accepted**: engine output state is Placed (or PossibleOnly).
  Only `ProposalReview.Approve` makes Accepted; Reject makes Rejected.
- **PossibleOnly is a general tier**, not a person: low cM (<20 default)
  with no shared-match support, or confidence < 0.20. (In the prototype
  only one match sat in this tier; nothing is hardcoded.)

## Implemented (`src/Genealogy.Dna/TreeBuilder/`)
- `Observations.cs` — Kit/Match/SharedMatch observations; CSV import
  (matches + shared matches, quoted names, service, longest segment).
- `RelationshipRanges.cs` — Shared-cM-Project-style ranges, candidates for a
  cM value ranked by log-distance fit, generations-to-MRCA per candidate,
  half relationships flagged. Candidates only; cM never proves.
- `DnaTreeBuilder.cs` — shared-match clustering (connected components,
  home kit excluded as a node so branches don't merge through home),
  per-match placement proposals: candidate list, hypothetical MRCA couple
  per cluster, unknown-connector chains both sides, evidence items
  (cM, range fit, shared matches, cluster density, longest segment),
  confidence = 0.45 fit + 0.25 shared (saturates 5) + 0.20 density +
  0.10 segments (saturates 10); tier PossibleOnly/Plausible/Supported/Strong.
  Removed-relationship direction is flagged unknown (blind).
- `ProposalReview.cs` — approve/reject/needs-review with history; approval
  credits reconstructed (virtual) kits on every connector/MRCA partner on
  the approved path (SegmentEvidence, source kit, cM, confidence, path);
  idempotent; rejection credits nothing.
- Cypher (`src/Genealogy.Graph/Cypher/TreeBuilderProjection.cs`): labels
  Proposal, Cluster; edges PROPOSED_PARENT_OF, PROPOSED_SPOUSE, IN_CLUSTER,
  PLACEMENT_FOR; schema + AI prompt state placed != accepted and
  PROPOSED_* is hypothetical, never proven.
- Synthetic sample (`SyntheticSample.cs`, `samples/synthetic-dna-matches.csv`)
  and console demo: `dotnet run --project src/Genealogy.Console -- dna-demo`
  builds 3 clusters / 6 placements, approves strongest, shows reconstructed
  credits and a Cypher proposal query.
- Tests: `tests/Genealogy.Graph.Tests/TreeBuilderTests.cs` (10 tests).

## Designed only / not yet
- Segment-position triangulation (needs segment coordinates per match),
  Leiden/community clustering beyond connected components, multi-path /
  pedigree-collapse handling, merging proposals into a real tree on
  approval (materialization + undo), persistence/SQLite loader, UI review
  screen, service-specific importers (Ancestry/FTDNA/MyHeritage exports
  into the CSV shape), age/date plausibility (blind engine has no dates).
