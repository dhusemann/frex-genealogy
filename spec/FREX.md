# Family Research Exchange (FREX) Specification

**Version:** 0.2.1
**Status:** Draft Standard
**Date:** 31 December 2026
**Supersedes:** FREX v0.2 (places profile added; no v0.2 decision reversed)

## Abstract

The Family Research Exchange (FREX) format is a database-independent
container and record model for exchanging genealogy *research*, not
only finished trees. A FREX container preserves permanent record
identity, competing assertions with evidence and provenance, DNA match
observations without raw genotype data, genogram records, research and
done-state, place records with a local overlay over a reference
gazetteer, consent and privacy restraints that travel per record, and
loss reports for every non-FREX rendering. GEDCOM 5.5.1 and GEDCOM 7.0
are import/export renderings of FREX data; they are not the record.

## Status of This Document

This document is a draft standard. It is not a product of the IETF,
W3C, ISO, or FamilySearch, and claims no endorsement by any of them.
The name "FREX" is a placeholder pending trademark clearance
(Section 19.1); the file extension and media type change with the
final name, record formats do not.

Distribution of this specification is under the Creative Commons
Attribution 4.0 International licence (CC BY 4.0). Reference
implementations are under the Apache License 2.0. Implementations of
required features are royalty-free; no patent claims are made on
required features and no certification fee applies (Section 19).

## Table of Contents

1. Introduction
2. Terminology
3. Conformance
4. Container Format
5. Identity
6. Record Model
7. Assertions
8. People, Relationships, and Birth Events
9. Dates and Places
10. DNA Records
11. Research State
12. Genogram Records
13. Sources, Citations, and Media
14. Change and Synchronisation
15. Security, Privacy, Consent, and Legal Restraints
16. Vendor-Direct Ingest
17. GEDCOM Rendering
18. Registries
19. Versioning, Naming, and Governance
20. Examples
21. Validation Rules
Appendix A. Decision Log
Appendix B. Open Questions
Appendix C. References

---

## 1. Introduction

### 1.1 Purpose

GEDCOM was designed to move a finished tree between programs.
Research does not work that way:

- Identity is unstable: cross-reference identifiers renumber on every
  export, so nothing can be tracked across files, synchronisations, or
  collaborators.
- Facts overwrite each other: a disputed date, a second candidate
  father, a hypothesis — a single-value format loses the losing claim.
- DNA has no home: kits, centimorgans (cM), segments, shared matches,
  and placements are squeezed into notes and custom tags that
  exporters strip.
- Research state is invisible: placed versus accepted, possible-only,
  brick walls, negative searches, and work already done cannot be
  exchanged, so collaborators redo each other's work.
- Vendor files hold more than GEDCOM carries: witnesses, flags, media
  regions, custom facts, DNA and place data. A GEDCOM round-trip is
  lossy by construction.

FREX addresses those five problems first. Everything else is
secondary.

### 1.2 Scope

This specification defines:

- the FREX container and its manifest (Section 4);
- permanent identity and conflict handling (Section 5);
- the assertion record model (Sections 6–7);
- people, relationships including social-group naming, and birth
  events (Section 8);
- dates and the two-layer place model with local sub-level exchange
  (Section 9);
- DNA kits, observations, segments, placements, reconstructed kits,
  and done-state, excluding raw DNA data (Section 10);
- research state (Section 11), genograms (Section 12), and sources
  and media (Section 13);
- changelog synchronisation (Section 14);
- security, privacy, consent, and legal-restraint flags (Section 15);
- vendor-direct ingest (Section 16) and GEDCOM rendering (Section 17);
- registries for extensible vocabularies (Section 18); and
- conformance classes and validation rules (Sections 3 and 21).

### 1.3 Out of Scope

FREX is deliberately not:

- a website, a synchronisation service, or a DNA matching engine;
- a replacement for source images or for citing them;
- a claim of truth: it exchanges claims and evidence so researchers
  can judge; confidence labels travel with the data and the standard
  does not decide who is right;
- legal advice (Section 15), or a route for laundering service-terms
  or consent restraints; or
- a carrier for full raw DNA data (Section 10.7).

### 1.4 Requirements Language

The key words "MUST", "MUST NOT", "REQUIRED", "SHALL", "SHALL NOT",
"SHOULD", "SHOULD NOT", "RECOMMENDED", "NOT RECOMMENDED", "MAY", and
"OPTIONAL" in this document are to be interpreted as described in
BCP 14 [RFC2119] [RFC8174] when, and only when, they appear in all
capitals, as shown here.

### 1.5 Normative and Informative Material

Sections 2–18 and Section 21 are normative. Section 1, Section 20
(examples), and the appendices are informative, except that the
decision log in Appendix A records decisions that normative text
implements; where Appendix A and normative text disagree, the
normative text governs and the discrepancy is a defect to report.

### 1.6 References

Normative and informative references are collected in Appendix C.
Bracketed labels such as [RFC2119] refer to that appendix.

---

## 2. Terminology

**Assertion.** A claim about a subject, with evidence, confidence,
and provenance (Section 7). The unit of exchange.

**Container.** A single zip archive with extension `.frex`
(Section 4).

**Done-state.** Per-match or per-person record of which standard work
items are complete (Section 10.6).

**Local overlay.** The researcher's own place layer above a reference
base (Section 9.4).

**Local sub-level.** The places exchange scope carrying only local
overlay additions (Section 9.6).

**Loss report.** A structured list of data a rendering or reader
could not represent, by kind and count (Sections 16–17).

**MRCA.** Most recent common ancestor; in placements, the MRCA couple
(Section 10.4).

**Placement.** A proposed connection of a DNA match to an MRCA couple
by an ordered path (Section 10.4).

**Profile.** The declared subset of record types a container carries
(Section 3.2).

**Reference base.** An external gazetteer imported as the read-only
place layer (Section 9.3).

**Tombstone.** A record marking a GUID as erased, retracted, or
merged, blocking resurrection (Sections 9.8 and 14).

**Workbench conclusion.** The currently preferred assertion for a
predicate, presented above the competing assertions, which are kept
(Section 7.3).

---

## 3. Conformance

### 3.1 Conformance Classes

A conformance claim MUST name its class. Classes are cumulative.

**Reader.** A Reader:

- MUST open all five profiles (Section 3.2);
- MUST preserve GUIDs exactly (Section 5);
- MUST honour privacy and consent flags (Section 15);
- MUST report dangling references and GUID conflicts without
  auto-merge (Section 5.2); and
- for places, MUST preview before writing, MUST NOT let reference
  data overwrite the local overlay, and MUST honour tombstones
  (Section 9.8).

**Writer.** A Writer is a Reader that additionally:

- MUST emit a valid manifest and record stream (Sections 4 and 6);
- MUST cite assertions whose confidence is not `possible`
  (Section 7.2);
- MUST include consent records for restricted data (Section 15.2);
  and
- MUST emit a loss report for any non-FREX rendering (Section 17).

**Sync.** A Sync implementation is a Writer that additionally
supports changelog exchange, per-record conflict reporting, and
retraction/erasure propagation with tombstones (Section 14).

**Validator.** A Validator checks a container against Section 21 and
reports grouped counts with capped examples. A validator ships with
the standard; conformance is self-declared by class plus validator
results. No certification fee applies.

### 3.2 Profiles

The manifest MUST declare exactly one profile. Records outside the
declared profile MUST NOT be present. An importer MUST NOT invent
data that the profile omits.

| Profile | Contents |
|---|---|
| `full` | All record types: people, assertions, relationships, sources, media, DNA, genogram, research state, places, changelog. |
| `facts-only` | Graph records and citations; no media or source images. MUST always be producible from a `full` container. The safe default for sharing. |
| `pure-genogram` | Genogram records only (Section 12) with person stubs (GUID, symbol kind, birth/death years, living masked). No tree, sources, or DNA. An importer MUST NOT invent genealogy from a genogram-only file. |
| `dna-only` | Kits, match observations, segments, placements, reconstructed kits, done-state, with person stubs (GUID, display name or masked, kit links). No full tree. |
| `places` | Place records only (Section 9), in `full` or `local` scope. No people, assertions about people, or DNA. An importer MUST NOT invent people or events from a places file, and MUST NOT treat a local-scope file as a complete gazetteer. |

### 3.3 Extensibility

Unknown record types, unknown vocabulary terms, and unknown fields
MUST be preserved verbatim through import, storage, and re-export
unless this specification states otherwise for a specific case.
Dropping, translating, or normalising an unknown relationship term
(Section 8.3) or place kind (Section 9.2) is non-conformant at every
conformance class. Extensions SHOULD use namespaced names
(Section 18.9).

---

## 4. Container Format

### 4.1 Archive

A FREX container is one zip archive [ZIP]:

- file extension: `.frex`;
- media type: `application/vnd.frex+zip` (placeholder, Section 19.1);
- character encoding: UTF-8 everywhere; no line-length limits; ANSEL
  MUST NOT be used;
- dates: ISO 8601 [ISO8601] with explicit precision and calendar
  (Section 9.1).

Entry names are case-sensitive and use `/` as the path separator:

```abnf
frex-entry   = manifest / graph / places / changelog
             / gedcom-rendering / legend / media-entry / source-entry
manifest     = "manifest.json"
graph        = "graph.jsonl"
places       = "places.jsonl"
changelog    = "changelog.jsonl"
gedcom-rendering = "gedcom.ged"
legend       = "legend.json"
media-entry  = "media/" 1*( unreserved / "/" )
source-entry = "sources/" 1*( unreserved / "/" )
unreserved   = ALPHA / DIGIT / "-" / "." / "_" / "~"
```

### 4.2 Required and Optional Entries

| Entry | Requirement |
|---|---|
| `manifest.json` | REQUIRED in every container. |
| `graph.jsonl` | REQUIRED except in the `places` profile, where `places.jsonl` may be the only record entry. |
| `media/` | REQUIRED in `full`; MUST NOT contain entries in `facts-only`. |
| `sources/` | REQUIRED in `full`; MUST NOT contain entries in `facts-only`. |
| `places.jsonl` | REQUIRED in the `places` profile; OPTIONAL otherwise. |
| `gedcom.ged` | OPTIONAL GEDCOM 7 rendering (Section 17). |
| `changelog.jsonl` | OPTIONAL (Section 14); format reserved in v0.2.1. |
| `legend.json` | REQUIRED when medical patterns are present (Section 12); otherwise OPTIONAL. |

A standalone places exchange MAY instead be a bare `.jsonl` file whose
first line is the places header (Section 9.6).

`graph.jsonl` and `places.jsonl` are JSON Lines [JSONL]: one JSON
object per line, one record per line, streamable at any size. A
reader MUST NOT require loading a whole record stream into memory; a
tree of 136,000 people is the reference scale.

### 4.3 Manifest

`manifest.json` is a single JSON object:

```json
{
  "frex": "0.2.1",
  "profile": "full",
  "producer": {"name": "example-program", "version": "1.0.0"},
  "created": "2026-12-31T05:37:00-06:00",
  "counts": {"person": 2, "assertion": 5, "place": 1},
  "checksums": {"graph.jsonl": "sha256:…"},
  "privacy": "living-masked",
  "consentSummary": [],
  "lossReports": []
}
```

| Field | Type | Requirement |
|---|---|---|
| `frex` | string | REQUIRED. Format version, semantic (Section 19.2). |
| `profile` | string | REQUIRED. One of Section 3.2. |
| `producer` | object | REQUIRED. `name` and `version` strings. |
| `created` | string | REQUIRED. ISO 8601 date-time with offset. |
| `counts` | object | REQUIRED. Record counts by `type`. |
| `checksums` | object | REQUIRED. Entry name to `sha256:` hex digest. |
| `privacy` | string | REQUIRED. `full`, `living-masked`, or `public` (Section 15.3). |
| `consentSummary` | array | REQUIRED. Consent scopes present (Section 15.2). |
| `lossReports` | array | REQUIRED, possibly empty (Sections 16–17). |

A reader MUST verify checksums before importing and MUST report a
mismatch as an error, importing nothing from the affected entry.

### 4.4 Protected Containers

A container MAY be password-protected zip (traditional ZipCrypto or
WinZip AES-128/192/256). Entry names and sizes MAY be listable
without the password; content MUST NOT be readable without it.

A reader:

- MUST prompt for the password and hold it only in a clearable
  buffer;
- MUST NOT log, store, or exchange the password, and MUST clear it
  after use;
- MUST complete decryption and integrity (CRC/authentication) checks
  before parsing; a wrong or missing password is a clear error and
  nothing is imported;
- MUST refuse a plain `--password` command-line argument
  (shell-history and process-list exposure); an environment variable
  or masked prompt is the permitted route.

Re-export MUST be plain unless protection is explicitly requested,
and the export report MUST state whether protection was applied. The
same rules apply when reading protected vendor containers (protected
zip GEDCOM, FTM `.ftmb` backup; Section 16).

### 4.5 Database Independence

FREX is database-independent. The canonical form is streamable records
(JSONL) in the container. No database engine, schema, or vendor
product is required to read, write, validate, or exchange it. SQLite,
PostgreSQL, graph stores, or flat files are local implementation
choices behind the format, never part of it. A conformant Reader on a
bare filesystem MUST suffice. SQLite MAY appear as an optional derived
index entry; it MUST NOT be the only copy of any record.

---

## 5. Identity

### 5.1 GUIDs

Every record — person, family, event, source, citation, kit, segment,
place, assertion, genogram record — MUST carry a permanent GUID.
UUIDv7 [RFC9562] is RECOMMENDED (sortable, time-ordered). A GUID:

- MUST NOT change after assignment;
- MUST NOT be reused for a different record, including after erasure
  (a tombstone retains the GUID, Sections 9.8 and 14);
- MUST be preserved exactly by importers. A program that renumbers
  identity is not FREX-conformant.

Same name is never identity. Two kits, two people, or two places with
the same name are different records until a human or a stated rule
merges them, and the merge MUST be recorded. Vendor-direct import
derives stable GUIDs from vendor identifiers so re-import of the same
vendor file keeps identity (Section 16).

### 5.2 Conflict Cases

Conflicts are handled by case and MUST NOT be auto-merged:

1. **Same GUID, same record.** Normal synchronisation; the changelog
   (Section 14) decides newest. If both sides changed the record, a
   per-record conflict is reported; whole-file failure MUST NOT occur.
2. **Same GUID, different people.** Collision or bad import. The
   validator flags it; both records are kept; one receives a new GUID
   with the old retained as alias in `mergedFrom`; a human decides.
3. **Different GUIDs, same person.** A duplicate merge keeps the
   survivor GUID; the losing GUID remains in `mergedFrom` and MUST
   still resolve; assertions from both records survive.
4. **GUID referenced, record missing.** A dangling reference is
   reported; a later changelog record MAY resolve it. It MUST NOT
   block import of the remaining records.

UUIDv7 makes accidental collision effectively impossible; conflicts in
practice indicate duplicates or bad imports and MUST stay visible.

---

## 6. Record Model

### 6.1 Common Fields

Every record is a JSON object with at least:

```json
{"type": "assertion", "id": "018f…-…-7…-…"}
```

| Field | Type | Requirement |
|---|---|---|
| `type` | string | REQUIRED. Registered record type (Section 18.2) or namespaced extension. |
| `id` | string | REQUIRED. GUID (Section 5.1). |
| `assertedBy` | string | REQUIRED on assertions and assertion-like records: researcher or source GUID. |
| `assertedAt` | string | REQUIRED with `assertedBy`: ISO 8601 date-time with offset. |
| `privacy` | string | OPTIONAL; default inherited from subject. `public`, `masked`, or `withheld` (Section 15.3). |
| `mergedFrom` | array of string | OPTIONAL. Losing GUIDs from merges (Section 5.2). |
| `origin` | object | OPTIONAL. Origin file, vendor identifier, service, and terms reference where data was obtained under terms (Section 15.5). |

### 6.2 Record Types

The initial record types are: `person`, `relationship`,
`birth-event`, `assertion`, `place`, `place-tombstone`, `kit`,
`match-observation`, `segment`, `triangulation-group`, `placement`,
`reconstructed-kit`, `done-state`, `research-log`, `source`,
`citation`, `media`, `media-region`, `genogram-symbol`,
`genogram-union`, `genogram-emotional-line`, `genogram-condition`,
`genogram-household`, `genogram-annotation`, `consent`, `tombstone`,
and `changelog-operation`. Registration and extension rules are in
Section 18.

### 6.3 References

Records reference each other by GUID, never by name or by position in
the file. A reference to a place is a place GUID, not a place string
(Section 9.2), so a rename or jurisdiction correction applies
everywhere at once.

---

## 7. Assertions

### 7.1 Assertion Record

The unit of exchange is the assertion: a claim, with its evidence.

```json
{
  "type": "assertion",
  "id": "018f0000-0000-7000-8000-000000000001",
  "subject": "018f0000-0000-7000-8000-000000000002",
  "predicate": "birthDate",
  "value": {"date": "1829-02-07", "precision": "day",
            "calendar": "gregorian", "qualifier": "exact"},
  "citations": ["018f0000-0000-7000-8000-000000000003"],
  "confidence": "supported",
  "assertedBy": "018f0000-0000-7000-8000-000000000004",
  "assertedAt": "2026-12-29T23:34:00-06:00",
  "note": "County record; see citation."
}
```

| Field | Requirement |
|---|---|
| `subject` | REQUIRED. GUID of the record the claim is about. |
| `predicate` | REQUIRED. Registered predicate (Section 18.3) or namespaced extension. |
| `value` | REQUIRED. Typed value; shape depends on predicate. |
| `citations` | REQUIRED unless `confidence` is `possible`. Array of citation GUIDs. |
| `confidence` | REQUIRED. `proven`, `supported`, `hypothesis`, `possible`, or `disproved`. |
| `assertedBy`, `assertedAt` | REQUIRED (Section 6.1), subject to Section 7.2. |
| `note` | OPTIONAL free text; subject to privacy masking (Section 15.3). |

### 7.2 Provenance

Every assertion names who asserted it and when. Anonymous assertions
are permitted only as `confidence: "possible"` imports from legacy or
vendor files, marked in `origin` with the origin file and vendor
identifier where present. Genogram claims (symbol kind, emotional
lines, conditions) are assertions with the same provenance
(Section 12).

### 7.3 Competing Assertions and the Workbench Rule

Conflicting assertions MUST coexist in exchange. Display MAY pick a
preferred assertion (the workbench conclusion: one birth date and one
death date per person, evidence decides), but exchange MUST NOT
delete the others. `disproved` assertions MUST be kept, with the
disproof cited, so the next researcher does not re-add a disproved
claim. Negative evidence ("searched X, not found", Section 11) is
supported and exchanges with the claim it bears on. Common acceptance
in copied online trees is weak evidence and MUST NOT outweigh a cited
primary record merely by repetition.

---

## 8. People, Relationships, and Birth Events

### 8.1 Person

A person record carries a GUID and references name assertions (birth,
married, adopted, display — each typed, none assumed), sex/gender
assertions, and event assertions. Living status is computed from
assertions, not stored as truth.

### 8.2 Relationship Record

A relationship is a record, not a pointer pair:

```json
{
  "type": "relationship",
  "id": "018f0000-0000-7000-8000-000000000010",
  "kind": "biological",
  "layer": "biological",
  "from": "018f0000-0000-7000-8000-000000000011",
  "to": "018f0000-0000-7000-8000-000000000012",
  "citations": ["018f0000-0000-7000-8000-000000000013"],
  "confidence": "supported",
  "assertedBy": "018f0000-0000-7000-8000-000000000004",
  "assertedAt": "2026-12-29T23:34:00-06:00"
}
```

The starter kinds for DNA and legal computation are `biological`,
`adoptive`, `foster`, `step`, `legal`, `guardian`, `spouse`, and
`partner`. A child MAY have several parent relationships of different
kinds at once. DNA computation MUST use biological relationships only.
Display MAY show any kind; biological and legal relationships MUST be
shown distinctly (icons or line styles), and the legal view MUST NOT
change DNA computation.

### 8.3 Social-Group Relationship Naming

Relationship type is **open vocabulary, not a closed enumeration**.
The kinds in Section 8.2 are a starter set, not the permitted set.
FREX actively supports social groups naming their own relationships,
in their own terms.

- **Social kinship is first-class**, alongside biological and legal:
  for example clan, tribe, moiety, sept, house, whānau, godparent,
  compadre/comadre, milk kin, sworn kin, fictive kin, clan mother,
  house father, elder, initiation kin, adoption into a clan or house,
  and namesake kin. The list is illustrative, never exhaustive; a
  term requires no approval to be exchanged.
- **Community-defined terms.** A relationship term record carries the
  term as written, language and locale/community (BCP 47 [RFC5646]
  plus a free-text community name), a gloss or definition if the
  source gives one, and who uses the term. The same spelling in two
  communities is two terms until a human equates them (Section 5.1).
- **Term as asserted.** The term is an assertion (Section 7).
  "Called uncle in the community" exchanges as exactly that; it MUST
  NOT be silently upgraded to a blood uncle or downgraded to a note.
- **Multiple concurrent terms.** One pair of people MAY carry several
  relationship records at once in different layers and vocabularies —
  biological cousin, clan brother, and godparent simultaneously. None
  overwrites another.
- **Layers stay distinct.** Biological, legal, and social layers are
  separate records with separate provenance. Social and legal terms
  MUST NOT feed cM expectation, and a biological finding MUST NOT
  delete or rename a social term.
- **No forced mapping.** A social term MUST NOT be mapped onto a
  blood term or any Section 8.2 kind to make it fit. An optional,
  explicitly labelled approximate equivalent MAY be recorded for
  display or search, marked approximate with its basis; the original
  term remains the record. GEDCOM rendering of unmappable terms goes
  in the loss report (Section 17), never into a guessed family link.
- **Unknown terms preserved.** A reader that does not recognise a
  term MUST preserve it verbatim — term, language, locale, gloss,
  provenance — through import, storage, and re-export (Section 3.3).
  Group membership (clan, tribe, house, or whānau as a group record
  with member relationships) exchanges the same way: the group names
  itself.

### 8.4 Birth Events

A birth event is one delivery, recorded once. It is the same record
seen from both sides — the child's birth and the mother/parents'
delivery are not two events and MUST NOT be duplicated as one event
per child plus a separate event on the parents.

```json
{
  "type": "birth-event",
  "id": "018f0000-0000-7000-8000-000000000020",
  "children": ["018f0000-0000-7000-8000-000000000021",
               "018f0000-0000-7000-8000-000000000022"],
  "parents": ["018f0000-0000-7000-8000-000000000023"],
  "zygosity": "unknown"
}
```

**Child side.** A child has exactly one birth event. That event
carries the child's workbench conclusion (Section 7.3): one birth
date and one birth place presented on top, with the competing date
and place assertions, their citations, and any negative evidence
kept underneath. A second birth-event record naming the same child
is a conflict to resolve (Section 5.2), never a second birth.
Siblings of a multiple birth share the one event, so they share its
concluded date and place; a source giving one twin a different date
or place is an assertion under the shared event, weighed in the
workbench, not a separate event for that twin.

**Parent side.** The mother/parents have one birth event per
delivery: a single birth is an event with one child, twins or
higher multiples are one event grouping all children of that
delivery, and each later delivery is its own event. Multiplicity
(`single`, `twin`, `triplet`, or higher) is derived from the child
count, not stored as an independent claim that could disagree with
it.

**Parents.** `parents` lists the biological parents of the delivery
where known. Either parent MAY be unknown: an absent parent means
unknown, and a placeholder person MUST NOT be invented to fill the
slot. Parentage itself remains an assertion (Sections 7 and 8.2);
adoptive, foster, step, and legal parents attach by relationship
records, not by rewriting the birth event.

**Zygosity.** `monozygotic`, `dizygotic`, `polyzygotic`, `mixed`,
or `unknown`. `unknown` is first-class; zygosity MUST NOT be
guessed from sex, appearance, or a copied tree. Multiple births
MUST be called out in rendering (identical bar, fraternal V, or
unknown dashed with `?` in genogram rendering, Section 12).

---

## 9. Dates and Places

### 9.1 Dates

A date value is an object:

```json
{"date": "1845-03-08", "precision": "day", "calendar": "gregorian",
 "qualifier": "exact", "phrase": "8 Mar 1845"}
```

- `precision`: `day`, `month`, `year`, `decade`, or `century`.
- `calendar`: `gregorian`, `julian`, `hebrew`, `french-republican`, or
  a registered extension (Section 18).
- `qualifier`: `exact`, `about`, `before`, `after`, or `between`.
- `phrase`: OPTIONAL original wording, preserved verbatim.

A date range is two endpoints, not a string. An open-ended period
(`from 1870`, `to 1880`) is endpoints with one side absent. A private
or withheld date is a typed value (`{"withheld": true}`), never a
fabricated date.

### 9.2 Place Record

A place is a GUID record with a full political-boundary chain
including country, county name without the word "County" (for
example "Lincoln, Lancaster, Nebraska, USA"), coordinates, and name
assertions over time. One record is referenced everywhere; assertions,
FAN (friends, associates/acquaintances, neighbours) links, and burials
reference the place GUID, not a place string.

```json
{
  "type": "place",
  "id": "018f0000-0000-7000-8000-000000000020",
  "layer": "local",
  "kind": "cemetery",
  "names": [{
    "name": "Example Cemetery", "kind": "current",
    "validFromYear": null, "validToYear": null, "language": "en",
    "citations": ["018f0000-0000-7000-8000-000000000021"],
    "confidence": "supported"
  }],
  "jurisdictions": [{
    "parentPlace": "018f0000-0000-7000-8000-000000000022",
    "parentUpstream": {"system": "geonames", "id": "0000000"},
    "validFromYear": 1825, "validToYear": null,
    "citations": ["018f0000-0000-7000-8000-000000000021"],
    "confidence": "supported"
  }],
  "coordinates": {"lat": 39.93, "lon": -91.41, "precision": "place"},
  "upstreamIds": [{"system": "geonames", "id": "0000000"}],
  "source": "local",
  "licence": "CC-BY-4.0",
  "privacy": "public",
  "assertedBy": "018f0000-0000-7000-8000-000000000004",
  "assertedAt": "2026-12-31T05:37:00-06:00"
}
```

- `layer` is `reference` or `local` (Sections 9.3–9.4).
- `kind` is open vocabulary: `populated`, `county`, `state`,
  `country`, `cemetery`, `church`, `farm`, `school`, and `historical`
  are a starter set. Unknown kinds MUST be preserved verbatim
  (Section 3.3).
- Same name is never identity (Section 5.1): two places with one name
  are different GUIDs until a human merges them, the merge recorded
  with `mergedFrom`.
- The display chain is derived, not stored as truth: name plus
  jurisdiction chain as of a stated year (Section 9.5), county without
  "County", full chain including country. A typed string (for example
  "Quincy, Adams County, IL") standardises to the chain ("Quincy,
  Adams, Illinois, USA") only by resolving to a place GUID. An
  unresolved string remains a string assertion; a GUID MUST NOT be
  guessed for it.

### 9.3 Reference Base Layer

Reference places come from an external gazetteer base imported from
user-supplied files — for example GeoNames TSV (with its admin1/admin2
code files for state and county names) or GNIS pipe-delimited data —
or cross-referenced by identifier to Getty TGN, FamilySearch Places,
Wikidata, or another named system. Import routes are the base's own
download or API terms, marked with origin (Section 15.5); scraping a
gazetteer is not a conformant import route.

- The reference layer is read-only in place. Re-importing a newer base
  updates reference rows in place under the **same GUID** (stable
  derivation from upstream system plus identifier, or a stored mapping
  that survives re-import) and reports added, changed, and removed
  counts. A base row removed upstream MUST be reported, not silently
  deleted while local records or assertions reference it.
- Upstream identifiers are cross-references, not identity. A place MAY
  carry several `upstreamIds`; one upstream identifier resolving to
  two local GUIDs is a conflict to report, never an auto-merge.
  Unresolved cross-reference rows MUST be reported by name or
  identifier, never guessed.
- Reference data is modern-biased by construction. A modern county
  assignment MUST NOT override a jurisdiction-as-of assertion
  (Section 9.5).

No single reference base is mandated. GeoNames (offline, CC BY) is
the usual reference layer, GNIS supplies US official names, and Getty
TGN, FamilySearch, and Wikidata serve as identifier cross-references.
Historical jurisdiction truth lives in the local overlay, because no
current gazetteer carries it.

### 9.4 Local Overlay Additions

The local overlay is the researcher's own layer above the reference
base, added to over time: local places the base lacks (cemetery,
church, farm, school, historical settlement, plot and lot
subdivisions), historical or variant names pinned onto a reference
place, jurisdiction-as-of assertions, coordinates, and upstream
cross-references. Each addition carries citations, confidence,
asserted-by, and licence like any assertion (Sections 7 and 9.7).

- **Upstream MUST NOT overwrite local.** A base re-import, a
  full-places import, or a synchronisation MUST NOT overwrite, rename,
  re-parent, or delete a local place or a local assertion pinned to a
  reference place. An upstream row matching a local place is skipped
  with a warning naming both GUIDs; merging them is a human decision
  (Section 5.2).
- Local corrections to reference data are overlay assertions, not
  edits to the reference row, so the next base update cannot erase the
  correction and the disagreement stays visible with its evidence.
- Sensitive local places (a living person's home or farm, a private
  burial plot) carry a privacy class (Section 15.3) and mask with it
  in every surface and export; coordinates mask with the place.

### 9.5 Historical Names and Jurisdiction As Of

A name is an assertion with a period: `validFromYear` and
`validToYear` (either side MAY be absent, meaning open-ended),
language, citations, and confidence. Historical, variant, and current
names coexist; display picks the name valid as of the event year;
exchange keeps all. A renamed place is one GUID with name assertions
over time, not a new place per name, unless the settlement itself
moved or split, which is a new GUID linked by a stated relationship
with its basis recorded.

Jurisdiction is likewise an assertion with a period: parent place
GUID (or upstream identifier where the parent has no local GUID yet),
valid-from and valid-to years, citations, and confidence. County
formation, boundary changes, and state or country changes are
successive jurisdiction assertions on one place GUID.

**As-of resolution.** Given a place GUID and a year, the chain is
built from the name and jurisdiction assertions valid in that year.
Where no assertion covers the year, or two conflicting assertions both
cover it, the result MUST report the gap or conflict with the
competing assertions; it MUST NOT fall back silently to the modern
chain. Negative evidence MAY support an as-of claim and exchanges with
it (Section 11). Parent GUIDs are linked explicitly; an importer MUST
NOT invent a parent GUID from a name string. An unlinked parent
remains an upstream identifier or a name assertion until a human links
it.

### 9.6 Sharing Format: Places JSONL and the Local Sub-Level

Places exchange as JSONL: in a container as `places.jsonl`, or
standalone as a bare `.jsonl` file. The first line is a header:

```json
{"type": "frex-header", "frex": "0.2.1", "profile": "places",
 "scope": "local", "producer": "example-program",
 "created": "2026-12-31T05:37:00-06:00",
 "counts": {"place": 12, "place-tombstone": 1},
 "licenceSummary": ["CC-BY-4.0"]}
```

One place or tombstone record follows per line, streamable, UTF-8,
GUIDs preserved. A header naming `"frex": "0.2"` with
`"profile": "places"` (pre-0.2.1 implementations) MUST be read as this
profile; writers MUST emit `0.2.1`.

- **Full scope** (`scope: "full"`) carries reference and local
  records. Every record carries its own source and licence
  (Section 9.7); a full export is only as shareable as its most
  restricted record, and the header licence summary MUST say so.
- **Local sub-level scope** (`scope: "local"`) carries only local
  overlay additions — local places, pinned names, jurisdictions, and
  cross-references, and local tombstones — plus the upstream
  identifiers needed to pin them onto the receiver's reference base.
  This is the default sharing level and the RECOMMENDED scope: a
  researcher shares their own location work without redistributing a
  third-party gazetteer, and the receiver applies it over their own
  base. A local file applied to a base lacking a pinned upstream
  identifier MUST report those records unresolved and held — never
  dropped, never guessed onto a same-named place.

Full-file exchange first stands (Appendix A): a places file is a
complete statement of its scope, not a delta. Changelog
synchronisation of place records (Section 14) is reserved the same
way as for other records.

### 9.7 Licences, Per Record

Licence travels per record, not per file (Section 15.4):

- **GeoNames** records: CC BY; attribution is required and the record
  carries source and licence so attribution survives re-export.
- **GNIS** records: public domain, marked as such.
- **Getty TGN, FamilySearch, Wikidata**, and similar systems:
  exchanged as identifiers and cross-references only, unless that
  system's licence expressly permits redistributing the data itself.
- **Local overlay** records: the sharer's stated terms in the
  `licence` field. Absent terms, the record is shared for the
  receiver's research use, not for republication, and a re-export
  MUST carry the original terms forward, not replace them.
- A record with unknown licence is exchanged as GUID, upstream
  identifiers, and facts only. Stripping source or licence fields on
  import or re-export is non-conformant; validators MUST flag
  licence-less reference records (Section 21).

### 9.8 Import Preview, Conflicts, and Tombstones

**Preview first; writes nothing.** Importing a places file of either
scope first produces a preview classifying every record as `New`,
`UpdateReference`, `ConflictLocal`, `Tombstone`, `SkipTombstoned`, or
`Invalid`, with counts and the GUIDs in each class. Nothing is written
until the researcher confirms.

- `UpdateReference` MAY update reference-layer rows in place under the
  same GUID. It MUST NOT touch local records or pinned local
  assertions.
- `ConflictLocal` — an incoming record that would overwrite, rename,
  re-parent, or tombstone-delete a local place or pinned local
  assertion — is held by default. It applies only with approval naming
  that exact GUID, for that import. There MUST NOT be a blanket
  "overwrite all local" approval, and approval of one GUID approves
  no other. Held conflicts stay listed until decided; declining one
  keeps the local record exactly as it was.
- **Tombstones:**

  ```json
  {"type": "place-tombstone",
   "id": "018f0000-0000-7000-8000-000000000020",
   "reason": "erasure", "mergedInto": null,
   "assertedBy": "018f0000-0000-7000-8000-000000000004",
   "assertedAt": "2026-12-31T05:37:00-06:00"}
  ```

  `reason` is `erasure`, `retraction`, or `duplicate`. Tombstones
  propagate through sharing and synchronisation and block
  resurrection: a later import carrying the tombstoned GUID is
  `SkipTombstoned`, reported, not revived, including when a reference
  base re-adds the upstream row. Un-tombstoning is a human decision
  recorded as a new assertion, never a side effect of import. A
  tombstone against a local place from another sharer is
  `ConflictLocal`, not an automatic delete. Erasure of one's own
  sensitive local place propagates as a tombstone with the place data
  purged and the GUID remaining (Section 15.6).
- Duplicate places (different GUIDs, same place) merge only by human
  decision (Section 5.2, case 3): survivor GUID kept, losing GUID in
  `mergedFrom` and still resolving, name and jurisdiction assertions
  from both survive, and references follow the survivor.

---

## 10. DNA Records

DNA is first-class in FREX, subject to the raw-data prohibition in
Section 10.7 and consent scopes in Section 15.2.

### 10.1 Kit

A kit record carries: GUID, service, owner person GUID, manager
(separate from owner; a manager MUST NOT be assumed to be the owner),
permission (`controlled`, `notes-only`, or `view-only`), primary flag,
and consent scope. One person MAY have many kits; one manager MAY
manage many owners. Name alone MUST NOT link kits; linking requires
explicit confirmation or near-identical cM across the same counterpart
kits, with the basis recorded. A pair sharing approximately 3,400 cM
MUST raise a duplicate or identical-twin warning.

### 10.2 Match Observation

A match observation records: kit pair, shared cM (weighted and
unweighted where available), segment count, longest segment, side
(`paternal`, `maternal`, `both`, or `unknown`), service, and date
observed. Observations are dated; a cM change is history, not an
overwrite.

### 10.3 Segment

A segment records chromosome, start and end positions, the coordinate
build named explicitly, cM, SNP count, and source kit. The build is a
REQUIRED field with no default assumption; GRCh37/hg19 and GRCh38/hg38
are supported first, because services still report both. Lift-over to
another build MUST be recorded as a new observation, never an
overwrite of the original segment. Triangulation groups are records
referencing segments.

```json
{"type": "segment", "id": "018f0000-0000-7000-8000-000000000030",
 "chromosome": "7", "start": 1000000, "end": 5000000,
 "build": "GRCh37", "cm": 12.4, "snps": 2100,
 "sourceKit": "018f0000-0000-7000-8000-000000000031"}
```

### 10.4 Placement

A placement connects a match to a proposed MRCA couple by an ordered
path: up through the MRCA couple and back down, every person on the
blood path named, never chained through an intermediate relative or a
spouse hop. Half relationships are named in the relationship label.

- `state`: `proposed`, `placed`, `accepted`, `rejected`, or
  `possible-only`. Placed is not accepted until a researcher accepts
  it.
- Evidence list and a cM-fit verdict against the placed relationship
  **to the kit owner**, not to the researcher.
- Blind building: placements are proposed from kit GUID or name, cM,
  segments, and shared matches only. A placement MUST NOT be seeded
  with the known tree, and a connector or MRCA name MUST NOT be
  invented for an unproven branch; it remains unassigned and is
  reported as such.

### 10.5 Status and Reconstructed Kits

Status colour is data: `solid`, `unplaced`, or `abnormal-cm`
(rendered black, blue, and orange respectively), with a reason. It
MUST be filterable and countable.

Every untested person MAY carry a reconstructed kit accumulating
segment evidence passing through them: source kit, path, confidence,
and coverage. A reconstructed kit MUST always be marked reconstructed
and MUST NOT be presented as tested, in every surface including
genogram badges.

### 10.6 Done-State

Done-state records, per match or person, which of markers, citation,
picture, tags, and notes are complete, so switching kits never redoes
finished work. Done-state counts are exchangeable. An export count is
what that export preserved, not a tree total (Section 17).

### 10.7 No Raw DNA Data

FREX MUST NOT carry, offer to carry, or embed full raw DNA data:
genotype files, VCF, BAM, or raw SNP arrays. It carries match
observations, cM, segments, placements, kit metadata, and consent
scope only. Raw data stays with the kit owner and the testing service;
a FREX file referencing a kit by GUID and service is the boundary.
Validators MUST reject containers containing raw genotype payloads
(Section 21).

---

## 11. Research State

Research state exchanges as records:

- research log entries;
- negative searches ("searched X, not found, date"), which MUST be
  supported and acknowledged wherever they bear on a claim
  (Sections 7.3 and 9.5);
- brick-wall flags with the evidence so far;
- open questions; and
- hypotheses as assertions with `confidence: "hypothesis"` and
  supporting and contradicting evidence linked. A likely-but-unproven
  parent remains likely-but-unproven in the file; it MUST NOT be
  silently promoted or dropped.

Auto-review proposals (new matches, cM changes, missing markers or
citations) exchange as proposals only. Nothing auto-accepts a
placement or edits an external site.

FAN clustering (friends, associates/acquaintances, neighbours,
witnesses, bondsmen, household members) and cemetery adjacency
(section, lot, plot, monument, sexton, lot owner) are research-state
inputs to the assertion workbench: they corroborate, capped so that
cluster volume alone cannot manufacture proof, and they convert to
assertions with provenance rather than deciding conclusions directly.

---

## 12. Genogram Records

Genogram support is full and professional, including for researchers
who use only part of it. **Cards and genogram symbols are
complementary**: the symbol carries shape and line meaning; the
attached compact card carries detail (name, dates, kit badge and
status). Exchange carries both. Renderers MUST offer combined mode
(the default), symbols-only, and cards-only. Selecting a symbol or its
card selects the same person.

- **Person symbol.** Kind: male square, female circle, unknown and
  nonbinary diamond, transgender inner-shape variants, intersex. Life
  status: deceased X, stillbirth, miscarriage, induced abortion,
  pregnancy. Index-person double outline. Placement brackets: adopted
  solid, foster dashed. Symbol kind is an assertion (Section 7).
- **Union line.** Kind: marriage, divorce (`//`), separation (`/`),
  cohabitation (dashed), engaged, committed (double), affair (dotted);
  start and end years.
- **Emotional line.** Kind: close, very close/fused, conflictual
  (zigzag), distant (dotted), cut-off, hostile, close-hostile,
  focused-on, neglect, abuse (arrows), harmonious, indifferent;
  direction where directed; provenance. Emotional claims MAY conflict;
  both sides exchange.
- **Medical condition.** Condition name, shading pattern slot (one
  slot is one condition per document; the legend exchanges in
  `legend.json`), age at onset, cause-of-death flag. A living person's
  conditions follow that person's privacy class and mask with the
  person (Section 15.3).
- **Household.** Label plus member GUIDs, rendered as a dotted
  outline.
- **Annotation.** Cultural, spiritual, occupation, or migration text
  and symbol, attached to a person or to the document.
- **Birth event** (Section 8.4) renders with twin connectors; multiple
  birth is always called out.

### 12.1 DNA Overlay on the Genogram

- **Kit badge** per person: kit GUID, service (colour: Ancestry green,
  MyHeritage teal, GEDmatch orange, FTDNA blue, 23andMe pink), and
  primary flag; or a reconstructed badge with coverage percentage,
  always marked; or untested, plain. Kit GUIDs exchange exact and
  copyable; living masking hides them with the person.
- **Match overlay** between displayed people: kit pair GUIDs, shared
  cM and segments, status colour (Section 10.5), placed relationship
  to the kit owner, expected cM range and fit verdict,
  half-relationship label, shared-match count, and cluster identifier
  for tinting.
- **MRCA highlight.** MRCA couple GUIDs plus ordered path person
  GUIDs, so a receiving program highlights the same path without
  recomputing.

DNA consent scope (Section 15.2) governs overlay exchange. The
`pure-genogram` profile carries no DNA overlay. GEDCOM has no home for
genogram records; GEDCOM rendering reports them in the loss report by
count and kind, never silently (Section 17).

---

## 13. Sources, Citations, and Media

- Source and citation are records with GUIDs. Citations attach per
  assertion or tag, not per person.
- Media are referenced by content hash; identical files are stored
  once. Media regions (crop and face boxes) are records referencing
  the media GUID plus geometry.
- Rights holder and licence are recorded per source and media item
  (Section 15.4). Facts are not copyrightable; transcriptions and
  photographs may be, which is why the `facts-only` profile MUST
  always be producible (Section 3.2).

---

## 14. Change and Synchronisation

Full-file exchange is the primary mechanism in v0.2.1. The changelog
format is reserved now so Sync-level conformance can ship without a
format break (Appendix A). Places exchange follows the same decision
(Section 9.6).

- `changelog.jsonl` is append-only: record operations (`add`,
  `update`, `merge`, `retract`) with GUID, timestamp, and author.
  Synchronisation is exchanging changelog tails, not re-downloading
  136,000 people because 20 changed.
- Retraction is a record, not a deletion. Nothing vanishes silently,
  except erasure of living-person data on request (Section 15.6),
  which leaves a tombstone GUID.
- Any number of changes synchronises, in batches, resumably, with
  per-record conflict reporting (Section 5.2, case 1) instead of
  whole-file failure. A synchronisation breaking point is a defect.

---

## 15. Security, Privacy, Consent, and Legal Restraints

Restraints travel with the data, per record, not as a blanket file
licence. Conformance means honouring the flags, not interpreting law.
The file carries machine-readable flags plus a human-readable note,
never legal advice.

### 15.1 Security Considerations

- Protected containers: Section 4.4. Passwords MUST NOT be logged,
  stored, exchanged, or passed as plain command-line arguments.
- Checksums (Section 4.3) detect corruption and tampering of entries;
  they are not signatures and do not authenticate a producer.
- Readers MUST treat record streams as untrusted input: stream rather
  than load whole, bound per-record size, and reject raw genotype
  payloads (Section 10.7) and path traversal in media entry names.
- Media filenames, notes, genogram conditions, kit GUIDs, and
  changelog history are all leak surfaces for masked data
  (Section 15.3) and MUST be masked consistently.

### 15.2 Consent

Restraints are consent records, not bans. If two researchers both
consent — and the kit owners and living people whose data it is have
consented to that scope — the exchange is allowed even under the
strictest governance, because the consent (who, what scope, when) is
recorded in the container. What is blocked is exchange beyond recorded
consent. Two researchers MUST NOT consent away a third person's
privacy or a kit owner's scope; that part stays masked or withheld
until that person consents too.

Each kit carries a consent scope (placement work, publication,
research, no redistribution). A kit shared for placement work is not
thereby shared for publication. Exchange exceeding a kit's scope is
non-conformant; validators MUST flag it (Section 21).

### 15.3 Privacy

Living-person records carry a `privacy` class (`public`, `masked`, or
`withheld`) and, where known, jurisdiction. Exporters MUST honour the
strictest class present. A masked export MUST NOT leak withheld values
in notes, media filenames, genogram conditions, kit GUIDs, or
changelog history. Masking MUST be consistent on every surface —
search, previews, reports, query answers, titles, and household
labels. A name masked in one surface and shown in another is a
failure. The manifest privacy declaration is `full`, `living-masked`,
or `public` (Section 4.3). Sensitive local places mask the same way,
coordinates included (Section 9.4).

### 15.4 Copyright and Licences

Rights are per item (Section 13). The `facts-only` profile is always
producible. Place records carry per-record source and licence
(Section 9.7); the local sub-level places scope exists so sharing
one's own location work never requires redistributing a licensed
reference base.

### 15.5 Terms of Service

Data obtained under a service's terms (for example match lists) MUST
be marked in `origin` with the service and a terms reference. The
format records the restraint; it does not launder it. Import routes
MUST be the service's own download or API terms (Sections 9.3 and 16);
scraping and unofficial APIs are not conformant routes.

### 15.6 Erasure and Correction

Retractions propagate through synchronisation (Section 14). A retracted
living-person record is purgeable from changelog history on request,
with the tombstone GUID remaining. Erasure of a sensitive local place
purges the place data and propagates as a tombstone (Section 9.8).

---

## 16. Vendor-Direct Ingest

Working directly with vendor files is better for data exchange than
GEDCOM round-trips. Vendor-direct is the preferred ingest path;
GEDCOM is the fallback.

Readers map vendor files into FREX assertions, preserve vendor
identifiers, and derive stable GUIDs from them (Section 5.1) so
re-import keeps identity:

- **TMG (The Master Genealogist).** Project folder (`.pjc` plus DBF
  tables, memo `.fpt`/`.dbt`) or zip, protected zip supported. People,
  names, tags and events, witnesses and roles, flags, citations,
  sources, places. Column-alias mapping; unmapped tables and columns
  are loss-reported by name.
- **Family Tree Maker.** `.ftmb` backup (zip container: embedded
  `.ftm`, embedded `.ged`, media) and `.ftm` tree (SQLite in modern
  FTM, opened read-only and immutable on a temporary copy). Heuristic
  extraction is permitted when Person, Family, and Event-shaped tables
  are recognisable and MUST be labelled heuristic. An opaque schema is
  reported with a probe summary; people MUST NOT be invented from it.
  An embedded GEDCOM imports normally.
- **RootsMagic.** `.rmtree`/`.rmgc` SQLite, read-only and immutable.
  Person, Name, Family, Child, Event, FactType, Place, Source,
  Citation, and Witness tables. Proprietary dates are kept raw and
  flagged, never reinterpreted. Other tables are loss entries.
- **Family Historian.** Project folder or its native GEDCOM 7 file
  directly. Extensions are harvested, not dropped: witnesses with
  role, custom fact and fact-set tags as events, media regions
  preserved. Other underscore tags are counted in the loss report.

Every reader MUST emit a loss report (unmapped tables, columns, and
tags, with counts); the report travels in the container manifest.
Loss MUST NOT be silent in either direction. Vendor files are
read-only inputs and MUST NOT be written. A FREX container MUST NOT
write back into a vendor format silently; vendor export, if built, is
a separate explicit rendering with its own loss report. Protected
vendor containers follow Section 4.4: decrypted in memory or temporary
storage only; passwords never enter the container. Import goes through
a preview (counts, loss, warnings, confirm or cancel) before anything
is written.

---

## 17. GEDCOM Rendering

GEDCOM 7 rendering (`gedcom.ged` entry or standalone export) is the
legacy bridge, not the record. GEDCOM 7 provides UTF-8 only, no line
limit, no CONC, GEDZIP (`.gdz`), `@VOID@`, ROLE/PHRASE, SCHMA
extension-tag URIs, CROP, shared notes, and EXID/UID. FREX sits above
that syntax with what GEDCOM 7 still lacks: required preserved
identity, assertions with confidence and asserted-by, DNA kits, cM,
segments, placements and reconstructed kits, simultaneous relationship
kinds, birth-event zygosity, genogram records, research and done
state, changelog synchronisation, consent restraints, and loss
reporting.

Import from GEDCOM 5.5.1 and 7.0 (including GEDZIP and protected zip)
and export to either MUST carry a loss report in both directions,
naming exactly what could not be represented or what the target strips
(genogram, DNA, assertions, and consent by count and kind). Places
render as their standard display chain (Section 9.2); place GUIDs,
upstream identifiers, historical names, jurisdiction-as-of periods,
and the reference/local layer distinction MUST be reported as loss.
Unmappable social relationship terms MUST be reported as loss, never
rendered as a guessed family link (Section 8.3). Proprietary tags are
reported as information grouped by tag, never silently treated as
standard facts. Loss is reported, never silent. An export count is
what that export preserved, not the tree total.

---

## 18. Registries

This section establishes IANA-style registries for FREX vocabularies.
Until a registry operator is designated, the registries are maintained
with this specification. Registration policies follow [RFC8126]:
**Specification Required** for core vocabularies, **First Come First
Served** for namespaced extensions. Open vocabularies (relationship
terms, place kinds) require no registration to be exchanged
(Sections 8.3 and 9.2); registration records starter terms only.

### 18.1 Profiles

`full`, `facts-only`, `pure-genogram`, `dna-only`, `places`.
Specification Required.

### 18.2 Record Types

The types in Section 6.2. Specification Required for unnamespaced
names; namespaced extensions First Come First Served (Section 18.9).

### 18.3 Assertion Predicates

Starter set includes `birthDate`, `deathDate`, `birthPlace`,
`deathPlace`, `name`, `sex`, and `gender`. Specification Required.

### 18.4 Relationship Kinds and Layers

Layers: `biological`, `legal`, `social`. Starter kinds:
Section 8.2. Social terms are open vocabulary and are not registered
as a closed set; a community term MAY be registered with its language,
locale, and gloss for discovery, without making registration a
condition of exchange.

### 18.5 Place Kinds and Upstream Systems

Starter place kinds: Section 9.2, open vocabulary. Upstream systems:
`geonames`, `gnis`, `getty-tgn`, `familysearch`, `wikidata`.
Specification Required for new upstream system identifiers, because
licence handling differs per system (Section 9.7).

### 18.6 Confidence, Privacy, and Consent Values

Confidence: `proven`, `supported`, `hypothesis`, `possible`,
`disproved`. Privacy: `public`, `masked`, `withheld`. Consent scopes:
`placement-work`, `publication`, `research`, `no-redistribution`.
Specification Required; these values carry conformance consequences.

### 18.7 Genogram Kinds

Symbol, union, and emotional-line kinds: Section 12.
Specification Required.

### 18.8 Coordinate Builds and Calendars

Coordinate builds: `GRCh37`, `GRCh38` (aliases `hg19`, `hg38` SHOULD
be normalised to the GRCh name on write and accepted on read).
Calendars: `gregorian`, `julian`, `hebrew`, `french-republican`.
Specification Required.

### 18.9 Extension Naming

Extension record types, predicates, and fields SHOULD be namespaced
with a reversed domain or a registered prefix, for example
`org.example.customFact`. Unnamespaced names are reserved for this
specification. Unknown extensions MUST be preserved (Section 3.3).

---

## 19. Versioning, Naming, and Governance

### 19.1 Name

The name must be trademark-clear, not confusingly similar to GEDCOM or
FamilySearch marks, and usable by anyone without permission. **FREX is
a placeholder until checked.** The extension and media type change
with the final name; record formats do not. Implementation MUST NOT be
blocked on the name; a trademark search is required before any public
release under a final name.

### 19.2 Versioning and Compatibility

Format versioning is semantic and declared in the manifest
(Section 4.3). Readers MUST accept the previous major version. A minor
version MAY add profiles, record types, and vocabulary; it MUST NOT
reverse a recorded decision (Appendix A) or change the meaning of an
existing field. The places header compatibility rule is in
Section 9.6.

### 19.3 Licences and Governance

Specification text: CC BY 4.0. Reference code: Apache License 2.0. No
patent claims on required features; no certification fee. Conformance
is self-declared by class (Section 3.1) plus the shipped validator.

---

## 20. Examples

All names and identifiers in this section are synthetic.

### 20.1 Minimal Full Container

`manifest.json` as in Section 4.3, with `graph.jsonl`:

```jsonl
{"type":"person","id":"018f0000-0000-7000-8000-000000000002"}
{"type":"assertion","id":"018f0000-0000-7000-8000-000000000001","subject":"018f0000-0000-7000-8000-000000000002","predicate":"birthDate","value":{"date":"1829-02-07","precision":"day","calendar":"gregorian","qualifier":"exact"},"citations":["018f0000-0000-7000-8000-000000000003"],"confidence":"supported","assertedBy":"018f0000-0000-7000-8000-000000000004","assertedAt":"2026-12-29T23:34:00-06:00"}
```

### 20.2 Local Sub-Level Places File

```jsonl
{"type":"frex-header","frex":"0.2.1","profile":"places","scope":"local","producer":"example-program","created":"2026-12-31T05:37:00-06:00","counts":{"place":1},"licenceSummary":["CC-BY-4.0"]}
{"type":"place","id":"018f0000-0000-7000-8000-000000000020","layer":"local","kind":"cemetery","names":[{"name":"Example Cemetery","kind":"current","validFromYear":null,"validToYear":null,"language":"en","citations":[],"confidence":"possible"}],"jurisdictions":[{"parentPlace":null,"parentUpstream":{"system":"geonames","id":"0000000"},"validFromYear":1825,"validToYear":null,"citations":[],"confidence":"possible"}],"upstreamIds":[],"source":"local","licence":"CC-BY-4.0","privacy":"public","assertedBy":"018f0000-0000-7000-8000-000000000004","assertedAt":"2026-12-31T05:37:00-06:00"}
```

### 20.3 JSON Schema (Informative Extract)

The following JSON Schema [JSONSCHEMA] extract illustrates the
assertion record. It is informative; Sections 6–7 are normative, and
a complete schema set is a validator deliverable (Section 21).

```json
{
  "$schema": "https://json-schema.org/draft/2020-12/schema",
  "$id": "https://example.invalid/frex/assertion.schema.json",
  "type": "object",
  "required": ["type", "id", "subject", "predicate", "value",
               "confidence", "assertedBy", "assertedAt"],
  "properties": {
    "type": {"const": "assertion"},
    "id": {"type": "string", "format": "uuid"},
    "subject": {"type": "string", "format": "uuid"},
    "predicate": {"type": "string", "minLength": 1},
    "value": true,
    "citations": {"type": "array",
                  "items": {"type": "string", "format": "uuid"}},
    "confidence": {"enum": ["proven", "supported", "hypothesis",
                            "possible", "disproved"]},
    "assertedBy": {"type": "string"},
    "assertedAt": {"type": "string", "format": "date-time"},
    "note": {"type": "string"}
  },
  "additionalProperties": true
}
```

`additionalProperties` is `true` deliberately: unknown fields are
preserved, not rejected (Section 3.3).

---

## 21. Validation Rules

A Validator (Section 3.1) MUST implement at least these rules, with
grouped counts, toggleable rules, capped examples, living persons
masked, and no raw record text in messages:

| Rule | Check |
|---|---|
| V-01 | Container structure and required entries per profile (Section 4.2). |
| V-02 | Manifest fields, version, profile, and checksums (Section 4.3). |
| V-03 | GUID uniqueness; same-GUID-different-person flagged (Section 5.2). |
| V-04 | Reference integrity; dangling references reported, not fatal (Section 5.2). |
| V-05 | Assertion completeness: citations unless `possible`; provenance present (Section 7). |
| V-06 | Date validity: precision, calendar, qualifier, endpoint order (Section 9.1). |
| V-07 | Profile/record-type match; no records outside the profile (Section 3.2). |
| V-08 | Privacy and consent declaration present; exchange beyond kit consent scope flagged (Section 15). |
| V-09 | Raw genotype payloads rejected (Section 10.7). |
| V-10 | DNA observation sanity: cM ranges, segment build named, duplicate-kit warning (Section 10). |
| V-11 | Genogram legend completeness when medical patterns present (Section 12). |
| V-12 | Place completeness: layer, source and licence present, name and jurisdiction periods valid, upstream identifiers well-formed (Section 9). |
| V-13 | Tombstoned GUIDs not also present as live records (Sections 9.8 and 14). |
| V-14 | Unknown relationship terms and place kinds preserved, not normalised (Sections 3.3, 8.3, 9.2). |
| V-15 | Loss report present on every non-FREX rendering (Sections 16–17). |

---

## Appendix A. Decision Log

Decisions recorded here are implemented by the normative text and
MUST NOT be reversed by a minor version (Section 19.2).

1. **Name placeholder.** FREX pending trademark clearance
   (Section 19.1).
2. **Full-file exchange first.** Changelog format reserved; Sync
   conformance ships later without a format break (Section 14).
   Places exchange follows the same decision (Section 9.6).
3. **Segment builds.** GRCh37 and GRCh38 first; build named on every
   segment; lift-over is a new observation (Section 10.3).
4. **Database independence.** JSONL canonical; no engine required
   (Section 4.5).
5. **No raw DNA.** Observations only; validators reject raw payloads
   (Section 10.7).
6. **Social relationship naming.** Open vocabulary, community-defined,
   never forced onto blood terms (Section 8.3).
7. **Consent enables exchange.** Two consenting researchers may
   exchange under the strictest governance within recorded consent;
   third-party consent cannot be waived by the pair (Section 15.2).
8. **Vendor-direct preferred.** GEDCOM is fallback; loss never silent
   (Sections 16–17).
9. **Places: reference base plus local overlay.** Upstream never
   overwrites local; local sub-level is the default sharing scope;
   per-record licence; tombstones block resurrection (Section 9).
10. **Licences.** Specification CC BY 4.0; reference code Apache 2.0;
    royalty-free; no certification fee (Section 19.3).

## Appendix B. Open Questions

1. **Final name.** Recommendation: keep FREX through draft; trademark
   search before public release; do not block implementation.
2. **JSONL versus SQLite in the container.** Recommendation: JSONL
   canonical; SQLite only as an optional derived index. Revisit if
   random-access import of very large trees proves too slow.
3. **Reference place base.** Recommendation: no mandated base;
   GeoNames as the usual layer, GNIS for US official names, Getty TGN,
   FamilySearch, and Wikidata as identifier cross-references;
   historical truth in the local overlay (Section 9.3).
4. **Registry operator.** The Section 18 registries need a designated
   operator before a 1.0 release.
5. **Complete JSON Schema set.** Section 20.3 is an extract; a full
   schema per record type is owed by the validator deliverable.

## Appendix C. References

### C.1 Normative References

- [RFC2119] Bradner, S., "Key words for use in RFCs to Indicate
  Requirement Levels", BCP 14, RFC 2119, March 1997.
- [RFC8174] Leiba, B., "Ambiguity of Uppercase vs Lowercase in RFC
  2119 Key Words", BCP 14, RFC 8174, May 2017.
- [RFC5646] Phillips, A. and M. Davis, "Tags for Identifying
  Languages", BCP 47, RFC 5646, September 2009.
- [RFC8126] Cotton, M., Leiba, B., and T. Narten, "Guidelines for
  Writing an IANA Considerations Section in RFCs", RFC 8126, June 2017.
- [RFC9562] Davis, K., Peabody, B., and P. Leach, "Universally Unique
  IDentifiers (UUIDs)", RFC 9562, May 2024.
- [ISO8601] ISO 8601, "Date and time — Representations for information
  interchange".
- [JSON] Bray, T., Ed., "The JavaScript Object Notation (JSON) Data
  Interchange Format", RFC 8259, December 2017.
- [ZIP] PKWARE, "APPNOTE — .ZIP File Format Specification".

### C.2 Informative References

- [JSONL] JSON Lines format, https://jsonlines.org/
- [JSONSCHEMA] JSON Schema, https://json-schema.org/
- [GEDCOM7] FamilySearch, "The FamilySearch GEDCOM Specification",
  version 7.0.
- [GEDCOM551] FamilySearch, "GEDCOM 5.5.1 Specification".
- [GEONAMES] GeoNames geographical database, CC BY 4.0,
  https://www.geonames.org/
- [GNIS] US Geological Survey, Geographic Names Information System.
- [TGN] Getty Research Institute, Thesaurus of Geographic Names,
  Linked Open Data, ODC BY 1.0.
