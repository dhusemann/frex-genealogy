# Persistence — SQLite store, FREX JSONL canonical

Imports survive restart. SQLite is a local store only; the canonical
form is database-independent FREX JSONL. Every table row holds one
FREX record as JSON (`type` + `id` + fields). Export writes those
records as JSONL; importing that file into a fresh store restores the
same records — no SQLite needed to read the export.

## Store

- Path: `GENEALOGY_DB` environment variable, else `./data/frex.db`
  relative to where the Api is run from.
- Tables: `people`, `families`, `assertions`, `negative_evidence`,
  `dna_alignments`, `places`, `place_tombstones`,
  `segment_observations`, `match_observations`, plus `meta` and
  `imports` (import log).
- Places keep reference rows, local overlay places, local annotations
  (historical names / jurisdiction periods / crossrefs pinned to a
  reference GUID), and tombstones distinct — upstream re-import still
  cannot overwrite local work after a restart.
- DNA rows are observations only (kit GUIDs/numbers, cM, segment
  coordinates on a named build, consent). Raw DNA is never stored;
  FREX import rejects raw-DNA keys.
- Workbench assertions, negative evidence, and DNA alignments persist
  with the tree; conclusions are recomputed from assertions, never
  stored as truth.

## Migrations

Schema versioned with `PRAGMA user_version`, applied in order on open
(current v2; v2 added the import log). A database newer than the
program supports is refused with an error — never silently downgraded.

## Api (thin status UI only)

- `GET /api/store/status` — path, schema version, counts, tree source,
  last import. The web UI shows this one status line; full UI design
  waits until features settle.
- `GET /api/store/export` — canonical FREX JSONL download.
- `POST /api/store/import` — body is FREX JSONL; unknown record types
  are reported and skipped, never guessed. Restores the tree view.
- `POST /api/store/backup` — consistent SQLite copy under
  `backups/` next to the store (VACUUM INTO). The JSONL export is the
  portable backup.

Tree imports (GEDCOM confirm, direct load, vendor confirm) save to the
store automatically and restore on Api startup.

## Gaps

- Kit registry, placements/review queue, FAN/cemetery rows, and
  genogram documents are not persisted yet.
- Places/workbench Api endpoints still serve the synthetic demo
  fixture; the store layer round-trips real data but those endpoints
  are not wired to it yet.
- No encryption at rest; protect the `.db` / export like any tree file.
