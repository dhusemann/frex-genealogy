# Blank DNA base first

Workflow order (project author, 2026-12-28):

1. **Blank DNA base** — create an empty DNA project/database. No tree.
2. **Import DNA first** — kits/matches/shared matches, GUID-keyed.
   Same name + different GUID = different kits, never merged.
3. **Import GEDCOM second** — full Ancestry export or FTM subset.
4. **Reconcile** — the cheat/key: DNA Markers GUID facts already on tree
   persons auto-link **exact GUID** to DNA-base kits.

Rules:

- Auto-link basis is exact DNA Markers GUID only. **Never name-only** —
  a same-named tree person without a marker GUID stays unmatched.
- A marker GUID on 2+ tree persons is a **duplicate**: reported, not
  linked, until project author resolves which person it belongs to.
- Unmatched kit GUIDs and unmatched tree marker GUIDs are reported.
- Manual linking (`ConfirmLink`) requires an explicit confirmation note.
- Placement proposals for linked match kits reconcile to the tree
  person; proposal state is unchanged (placed ≠ accepted).

Code: `src/Genealogy.Graph/Importers/DnaBaseProject.cs`
(`DnaBaseProject`, stages Blank → DnaImported → TreeImported → Reconciled).

API: `GET /api/dna-base`, `POST /api/dna-base/reset`,
`POST /api/dna-base/import-demo-dna`,
`POST /api/dna-base/import-sample-tree`, `POST /api/dna-base/reconcile`.

UI: "DNA base first" tab, steps 1–4 as buttons, links + reconcile
report (auto/confirmed/unmatched/duplicate counts, placement notes).

Tests: `DnaBaseProjectTests` — blank→DNA→GEDCOM auto-link, duplicate
reported not linked, same-name no-marker stays unmatched, confirm-link
requires note, placement reconciliation keeps Placed state.
