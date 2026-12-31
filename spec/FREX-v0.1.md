# Family Research Exchange (FREX) — Draft Standard v0.1

*Drafted 29 Dec 2026 for the project author's genealogy program. A research
exchange format, not a tree dump. GEDCOM 5.5.1 / 7.0 are import/export
formats; FREX is the lossless research record.*

## 1. Why

GEDCOM was designed to move a finished tree between programs. Research does
not work that way:

- Identity is unstable: xrefs renumber on every export, so nothing can be
  tracked across files, syncs, or collaborators.
- Facts overwrite each other: a disputed date, a second candidate father,
  a hypothesis — the format holds one value, so the losing claim is lost.
- DNA has no home: kits, cM, segments, shared matches, and placements are
  squeezed into notes and custom tags that exporters strip.
- Research state is invisible: placed vs accepted, possible-only, brick
  walls, negative searches, and work already done cannot be exchanged, so
  collaborators redo each other's work.

FREX fixes those four things first. Everything else is secondary.

## 2. Container

- One zip archive, extension `.frex`, media type
  `application/vnd.frex+zip`.
- Required entries:
  - `manifest.json` — format version, producer, created, counts, checksums
  - `graph.jsonl` — one JSON object per line, one record per line, streamable
    at any size (a 136,000-person tree must never require loading whole)
  - `media/` — photos and documents, referenced by content hash
  - `sources/` — source images/pages, referenced by content hash
- Optional entries: `gedcom.ged` (a GEDCOM 7 rendering for legacy tools),
  `changelog.jsonl` (see §9).
- UTF-8 everywhere. No line-length limits. No ANSEL. Dates ISO 8601 with
  explicit precision and calendar (see §6).

## 3. Identity

- Every record — person, family, event, source, citation, kit, segment,
  place, assertion — carries a permanent GUID (UUIDv7 preferred: sortable,
  time-ordered). GUIDs never change and are never reused.
- Importers must preserve GUIDs. A program that renumbers identity is not
  FREX-conformant.
- Merging two records keeps both GUIDs: the survivor lists the merged GUID
  in `mergedFrom`, so old references still resolve.
- Same name is never identity. Two kits, two people, two places with the
  same name are different records until a human or a stated rule merges
  them, and the merge is recorded.

## 4. Assertions, not facts

The unit of exchange is the **assertion**: a claim, with its evidence.

```json
{"type":"assertion","id":"…","subject":"person-guid","predicate":"birthDate",
 "value":{"date":"1829-02-07","precision":"day","calendar":"gregorian"},
 "citations":["citation-guid"],"confidence":"proven|supported|hypothesis|possible|disproved",
 "assertedBy":"researcher-guid","assertedAt":"2026-12-29T23:34:00-06:00",
 "note":"…"}
```

- Conflicting assertions coexist. A birth date from a primary record and a
  different one from an online tree are both exchanged, each with its
  citation and confidence. Display picks a preferred assertion; exchange
  never deletes the others.
- `disproved` assertions are kept, with the disproof cited — so the next
  researcher does not re-add Burdette Royalty as a birth father.
- Every assertion names who asserted it and when. Anonymous facts are
  allowed only as `confidence:"possible"` imports from legacy files, marked
  with their origin file.

## 5. People, families, relationships

- Person: GUID, name assertions (birth, married, adopted, display — each
  typed, none assumed), sex/gender assertions, living flag computed, not
  stored as truth.
- Relationship is a record, not a pointer pair:
  `{"type":"relationship","kind":"biological|adoptive|foster|step|legal|guardian|spouse|partner", …}`
  A child may have several parent relationships of different kinds at once.
  DNA math uses biological only; display may show any kind.
- Birth event is a record grouping siblings: single / twin / triplet…,
  zygosity `monozygotic|dizygotic|polyzygotic|mixed|unknown`. Unknown is
  first-class; zygosity is never guessed. Multiple births are always
  called out.
- Places: full political-boundary chain with country, plus coordinates and
  a place GUID, so "Lincoln, Lancaster, Nebraska, USA" is one record
  referenced everywhere, fixed once, fixed everywhere.

## 6. Dates

- ISO 8601 value + `precision` (day/month/year/decade/century) +
  `calendar` (gregorian/julian/hebrew/french-republican/…) +
  qualifier (`exact|about|before|after|between`) + optional phrase.
- A date range is two endpoints, not a string. "Bet. 1935–1940" imports as
  a range, not as an unparseable warning.
- Private/withheld dates are a typed value, not a fake date.

## 7. DNA — first-class

- **Kit**: GUID, service, owner person GUID, manager (separate from owner),
  permission (`controlled|notes-only|view-only`), primary flag. One person,
  many kits. One manager, many owners. Name alone never links kits; linking
  requires explicit confirmation or near-identical cM across the same
  counterpart kits, and the basis is recorded.
- **Match observation**: kit pair, shared cM (weighted/unweighted), segments,
  longest segment, side (paternal/maternal/both/unknown), service, date
  observed. Observations are dated — cM changes are history, not overwrites.
- **Segment**: chromosome, start/end (build named), cM, SNPs, source kit.
  Triangulation groups are records referencing segments.
- **Placement**: match → proposed MRCA couple + path, state
  `proposed|placed|accepted|rejected|possible-only`, evidence list,
  cM-fit verdict against the placed relationship to the kit owner.
  Placed is not accepted until a researcher accepts it.
- **Status colour** is data: `solid|unplaced|abnormal-cm` (black/blue/orange),
  with the reason. Filterable, countable.
- **Reconstructed kit**: every untested person may carry one, accumulating
  segment evidence passing through them — source kit, path, confidence,
  coverage. Always marked reconstructed, never presented as tested.
- **Done-state**: per match/person, which of markers, citation, picture,
  tags, notes are done, so switching kits never redoes finished work.
  Counts are exchangeable.

## 8. Research state

- Research log entries, negative searches ("searched X, not found, date"),
  brick-wall flags with the evidence so far, open questions.
- Hypotheses are assertions with `confidence:"hypothesis"` and their
  supporting/contradicting evidence linked. A likely-but-unproven father
  stays likely-but-unproven in the file, not silently promoted or dropped.

## 9. Change and sync

- `changelog.jsonl`: append-only record operations (add/update/merge/
  retract) with GUID, timestamp, author. Sync is exchanging changelog
  tails, not re-downloading 136,000 people because 20 changed.
- Retraction is a record, not a deletion. Nothing vanishes silently.
- A sync breaking point is a defect: any number of changes syncs, in
  batches, resumably, with per-record conflict reporting instead of
  whole-file failure.

## 10. Privacy

- Living people: masking is a view/export option with stated rules, applied
  consistently on every surface. The exchange file itself carries a
  `privacy` declaration: full, living-masked, or public.
- DNA data carries its own consent scope per kit. A kit shared for
  placement work is not thereby shared for publication.

## 11. Conformance

- A validator ships with the standard: structure, GUID uniqueness,
  reference integrity, assertion completeness (every non-possible assertion
  cited), date validity, DNA observation sanity, privacy declaration.
  Grouped counts, toggleable rules, examples capped, living masked.
- Legacy bridge: GEDCOM 5.5.1 and 7.0 (incl. GEDZIP) import with a loss
  report naming exactly what could not be represented; export with a loss
  report naming what the target format strips. Loss is reported, never
  silent.
- Versioning: semantic, in the manifest. Readers must accept the previous
  major version.

## 12. What FREX deliberately is not

- Not a website, not a sync service, not a DNA matching engine.
- Not a replacement for source images or for citing them.
- Not a claim of truth: it exchanges claims and evidence so researchers
  can judge. Confidence labels travel with the data; the standard does not
  decide who is right.

---

*Open questions for Project author: name (FREX is a placeholder), JSONL vs SQLite
inside the container, segment coordinate builds to support first, and
whether changelog sync or full-file exchange ships first.*

## 13. Name and legal constraints (added 29 Dec 2026)

The name is the stickler point: a standard name must be trademark-clear,
not confusingly similar to GEDCOM/FamilySearch marks, and usable by anyone
without permission. FREX is a placeholder until checked. The format itself
must be implementable royalty-free: specification published under a
permissive licence (e.g. CC BY for the text, Apache 2.0 for reference
code), no patent claims on required features, no certification fee.

Legal restraints travel with the data, per record, not as a blanket file
licence:

- **Privacy law**: living-person records carry a `privacy` class
  (public / masked / withheld) and, where known, jurisdiction. Exporters
  must honour the strictest class present; a masked export must not leak
  the withheld values in notes, media filenames, or changelog history.
- **DNA consent**: each kit carries consent scope (placement work,
  publication, research, no redistribution). An exchange that exceeds a
  kit's scope is non-conformant, and validators flag it.
- **Copyright**: source images and text carry rights holder and licence
  per item. Facts are not copyrightable; transcriptions and photos may be.
  The container separates facts (graph) from media so a facts-only export
  is always possible.
- **Terms of service**: data obtained under a service's terms (e.g. match
  lists) is marked with origin and terms reference; the format records
  the restraint, it does not launder it.
- **Right to erasure / correction**: retraction records (§9) propagate
  through sync; a retracted living-person record must be purgeable from
  changelog history on request, with a tombstone GUID remaining.
- **No legal advice in the file**: restraints are machine-readable flags
  plus human-readable note; conformance means honouring flags, not
  interpreting law.

## 14. Genogram records (added 30 Dec 2026)

Professional genogram data is exchanged, not redrawn from scratch.
Cards and genogram symbols are complementary: the symbol carries
shape/line meaning, the attached card carries detail; exchange carries
both the symbol records and the card fields, and renderers may show
combined, symbols-only, or cards-only.

- **Person symbol**: gender symbol kind (male/female/unknown/nonbinary/
  transgender variants/intersex), life status (deceased, stillbirth,
  miscarriage, induced abortion, pregnancy), index-person flag,
  placement brackets (adopted/foster). Symbol kind is an assertion with
  provenance, like any other claim.
- **Union line**: kind (marriage, divorce, separation, cohabitation,
  engaged, committed, affair), start/end years.
- **Emotional line**: kind (close, very close/fused, conflictual,
  distant, cut-off, hostile, close-hostile, focused-on, neglect, abuse,
  harmonious, indifferent), direction where directed, provenance —
  emotional claims are assertions and may conflict; both sides exchange.
- **Medical condition**: condition name, shading pattern slot (one slot
  = one condition per document, legend exchanged), age at onset,
  cause-of-death flag. Living-person conditions follow the privacy
  class of §13 and mask with the person.
- **Household**: label + member GUIDs (dotted outline).
- **Annotation**: cultural/spiritual/occupation/migration text + symbol,
  attached to a person or the document.
- **Birth event**: children + zygosity (unknown first-class, never
  guessed); multiple birth always called out in rendering.

### DNA matching overlay on the genogram

- **Kit badge** per person: kit GUID, service, primary flag; or
  reconstructed-kit badge with coverage percent, always marked
  reconstructed, never presented as tested. Untested is plain.
- **Match overlay** between displayed people: kit pair GUIDs, shared cM,
  segments, status colour (black solid/placed, blue unplaced, orange
  abnormal-cM), placed relationship to the kit owner, expected cM range
  and fit verdict, half-relationship label, shared-match count,
  cluster id for tinting.
- **MRCA highlight**: MRCA couple GUIDs + ordered path person GUIDs
  (up through the MRCA couple and back down, every person named), so a
  receiving program highlights the same path without recomputing it.
- Kit GUIDs exchange copyable and exact; living masking hides kit GUIDs
  with the person. DNA consent scope (§13) governs overlay exchange.

GEDCOM has no home for genogram records: GEDCOM export reports them in
the loss report by count and kind, never silently (§11).

### Pure genogram exchange profile (project author, 30 Dec 2026)

A FREX container may carry genogram only: symbols, unions, emotional
lines, medical patterns, households, annotations — with person stubs
(GUID, sex/gender symbol, birth/death years, living masked) and no
full tree, sources, or DNA. For clinical/social-work exchange where
the diagram is the record and the genealogy is not. Same consent and
privacy restraints (§13); medical pattern legend travels in container;
importer must not invent genealogy from a genogram-only file.

## 15. Vendor-direct reading (added 30 Dec 2026)

Project author: working directly with vendor files is better for data
exchange than GEDCOM round-trips. FREX therefore treats
vendor-direct as the preferred ingest path and GEDCOM as fallback:

- Readers for TMG project DBFs, RootsMagic SQLite, Family
  Historian project/native GEDCOM 7, and FTM SQLite (heuristic)
  map into FREX assertions with vendor IDs preserved and stable
  GUIDs derived from them, so re-import keeps identity.
- Every reader emits a loss report (unmapped tables/columns/tags
  with counts); the report travels in the container. Loss is
  never silent, in either direction.
- Vendor files are read-only inputs; a FREX container never
  writes back into a vendor format silently — vendor export, if
  ever built, is a separate explicit rendering with its own loss
  report, like GEDCOM rendering (§11).
- Protected containers (password zip, FTM backup) are decrypted
  in memory/temp only; passwords and consent restraints (§13)
  never enter the container.
