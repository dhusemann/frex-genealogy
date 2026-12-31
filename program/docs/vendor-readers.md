# Direct vendor file readers (2026-12-30)

Project author: "if we had tmg data exchange format working directly
with vendor files would be much beta [better] for data exchange"
+ "family historian also" + "it also exports native gedcom 7"
+ "build it".

**Vendor-direct is the preferred exchange path; GEDCOM is the
fallback** when a vendor file is unavailable or its schema is
opaque. Every reader is read-only (vendor files never written),
produces the common vendor model (people/names/families/events/
witnesses+roles/citations/places/flags) with **stable GUIDs
derived from vendor IDs** (re-import keeps identity; name is
never identity), a **loss report** for anything unmapped (never
silent), and living masking on projection to the tree view.
Import goes through a preview dialog (counts/loss/warnings ->
confirm/cancel), same as GEDCOM/kit import.

```
dotnet run --project src/Genealogy.Console -- vendor-import <path> [--vendor Tmg|RootsMagic|FamilyHistorian|FamilyTreeMaker] [--password-env VAR | --password-prompt]
```
Web UI: Validate tab -> **Vendor-direct import** card.
API: `POST /api/vendor/import/preview|{id}/confirm|{id}/cancel`.

## TMG (The Master Genealogist)

- Input: project folder (.pjc + DBF tables) or zip upload
  (protected zip supported).
- Own DBF reader (dBase III/IV + Visual FoxPro, memo .fpt/.dbt,
  deleted rows, cp1252 text) — no heavy dependencies.
- Table/column naming varies by TMG version/dataset, so mapping
  is **column-alias driven**: people, names, tags/events,
  witnesses/roles, flags, citations, sources, places. Unmapped
  tables/rows and numeric tag-type IDs land in the loss report
  with their actual columns named.
- Families synthesized from father/mother links.

## RootsMagic

- Input: .rmtree/.rmgc SQLite, opened read-only/immutable on a
  temp copy.
- Maps PersonTable, NameTable, FamilyTable, ChildTable,
  EventTable, FactTypeTable, PlaceTable, SourceTable,
  CitationTable, WitnessTable when present; every other table
  is a loss entry with schema named.
- RootsMagic proprietary date strings are kept raw and flagged
  when a year cannot be extracted — never reinterpreted.

## Family Historian

- Input: project folder (finds the .ged; .fh_proj is a pointer)
  or the GEDCOM file itself. **FH native GEDCOM 7** is read
  directly (any version works; protected zip too).
- FH extensions harvested, not dropped: `_WITN` witnesses with
  ROLE, custom fact/fact-set tags as events, media regions
  `_AREA`/`_CROP` preserved in notes, other underscore tags
  counted in the loss report.
- Validator: FH GEDCOM 7 synthetic validates 0 errors; FH
  extensions surface as custom-tag info.

## Family Tree Maker

- Extends the .ftm/.ftmb probe: when Person/Family/Event-shaped
  tables with recognisable columns exist, people/families/events
  extract heuristically. The schema is proprietary/versioned, so
  extraction **says it is heuristic**, unmapped tables are loss
  entries, child links may be partners-only, and an opaque
  schema throws with the probe summary instead of inventing
  people. GEDCOM export from FTM remains the fallback.

## FREX note

Vendor-direct reading is how data enters; FREX
(~/workspace/genealogy/research-exchange-standard.md §15) is how
it exchanges onward — vendor GUIDs/IDs preserved in assertions,
loss report travels with the container, GEDCOM rendering is the
legacy fallback with its own loss report.

## Gaps

- TMG: real-project column variants beyond the alias sets will
  surface as loss entries until aliases are extended from a real
  sample; sentence templates/memos beyond memo fields not mapped.
- RootsMagic: media, DNA, tasks, research log tables unmapped
  (loss-reported); date decoding not attempted.
- FH: fact-set definitions, query/plugin data, media files
  themselves not imported (regions/notes only).
- FTM: heuristic only; no child-link or citation extraction yet.
- Vendor result installs as tree projection; structured
  witnesses/flags/citations summarised in notes there (full
  model retained in the import result).
