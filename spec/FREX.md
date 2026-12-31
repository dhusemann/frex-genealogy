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
   - 9.1 Dates
   - 9.2 Place Record
   - 9.3 Reference Base Layer
   - 9.4 Local Overlay Additions
   - 9.5 Historical Names and Jurisdiction As Of
   - 9.6 Sharing Format: Places JSONL and the Local Sub-Level
   - 9.7 Licences, Per Record
   - 9.8 Import Preview, Conflicts, and Tombstones
   - 9.9 Location Standard: One Standard Place Record
   - 9.10 Street Addresses
   - 9.11 Container Locations
   - 9.12 Place-Management Tool and the Shared Places Store
   - 9.13 Location Conformance and Validation
   - 9.14 Geocoding and Bulk Place Management
   - 9.15 Event Location Edit Propagation and Investigation Guidance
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
assertions over time. One standard place record is referenced
everywhere (Section 9.9); assertions, FAN (friends,
associates/acquaintances, neighbours) links, and burials reference
the place GUID, not a place string. A place MAY also carry a
container parent (Section 9.11), structured street addresses
(Section 9.10), media references, and adjacency references; none of
these is part of the place name or of the jurisdiction chain.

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
  "parentPlaceGuid": null,
  "addresses": [],
  "mediaRefs": [],
  "adjacencyRefs": [],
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
  `country`, `cemetery`, `church`, `hospital`, `farm`, `school`,
  `historical`, `section`, `lot`, `plot`, `building`, `ward`, `room`,
  and `field` are a starter set. Unknown kinds MUST be preserved
  verbatim (Section 3.3).
- `parentPlaceGuid` is the GUID of the containing place, or `null`
  or absent when the place has no container (Section 9.11). It is
  distinct from a jurisdiction assertion's `parentPlace`, which names
  the political or administrative parent (Section 9.5). The two MUST
  NOT be used interchangeably.
- `addresses`, `mediaRefs`, and `adjacencyRefs` are defined in
  Sections 9.10 and 9.11. Each is OPTIONAL on read; a Writer that has
  the data MUST emit it in those fields, not folded into a name.
- Same name is never identity (Section 5.1): two places with one name
  are different GUIDs until a human merges them, the merge recorded
  with `mergedFrom`.
- The display chain is derived, not stored as truth: name plus
  jurisdiction chain as of a stated year (Sections 9.5 and 9.9),
  county without "County", full chain including country where known,
  partial where not, and never completed by invention. A typed string
  (for example "Quincy, Adams County, IL") standardises to the chain
  ("Quincy, Adams, Illinois, USA") only by resolving to a place GUID.
  An unresolved string remains a string assertion with its original
  wording preserved (Section 9.9); a GUID MUST NOT be guessed for it.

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

### 9.9 Location Standard: One Standard Place Record

Sections 9.9–9.13 are the FREX location standard. They define how a
place is standardised once, how its jurisdiction chain and street
address are kept apart, how places contain other places, and how a
separate place-management tool shares the same places store as a
genealogy program. Terms in this section: a **standard place record**
is the one concluded place record for a distinct location; the
**jurisdiction chain** is its political or administrative ancestry;
a **container place** physically or organisationally contains other
places (Section 9.11); and **original wording** is the location text
exactly as a source or researcher recorded it.

#### 9.9.1 One standard record per distinct place

- There MUST be exactly one standard place record, with one GUID,
  for each distinct place in a container or shared places store.
  Every event, assertion, burial, residence, FAN link, and person
  card that refers to that place MUST reference that GUID
  (Sections 5.1 and 6.3), never a place string and never a second
  record created for the same place.
- Spelling variants, abbreviations, historical and variant names,
  jurisdiction changes, address changes, and container changes do
  NOT create a new standard place record. They are name, jurisdiction,
  address, or containment assertions on the one record
  (Sections 9.5, 9.10, and 9.11). The exception in Section 9.5
  stands: a settlement that itself moved or split is a new GUID,
  linked to the old by a stated relationship with its basis recorded.
- The standard record is the workbench conclusion for the place
  (Section 7.3). Competing name, jurisdiction, address, and
  containment assertions MUST be kept underneath it with citations,
  confidence, and provenance; standardising a place MUST NOT delete
  the losing claim.
- Same name is never identity. Two distinct places that share a name
  are two standard records with two GUIDs until a human merges them.
  When duplicates of one place are found, they MUST be merged by the
  rule in Sections 5.2 and 9.8: survivor GUID kept, losing GUID in
  `mergedFrom` and still resolving, assertions from both surviving,
  and references following the survivor. A validator MAY flag
  candidate duplicates (matching normalised name, chain, coordinates,
  or upstream identifier) but MUST NOT auto-merge them.
- An unresolved location string is not a place. It remains a string
  assertion with its original wording (Section 9.9.3) in an
  unresolved queue until a human resolves it to a standard place
  record. A GUID MUST NOT be guessed for it from a same-named place,
  from coordinates, or from a modern map.

#### 9.9.2 The jurisdiction chain

The jurisdiction chain is derived from jurisdiction assertions
(Section 9.5), smallest jurisdiction first, in this order where the
levels exist:

```text
city, county, state, country
```

for example "Lincoln, Lancaster, Nebraska, USA". Equivalent
administrative levels in other countries (municipality, district,
province, region, and the like) occupy the position their political
hierarchy gives them; an additional level, such as a township, MAY
appear in its true position. A level MUST NOT be forced into a
city, county, or state slot it does not occupy.

- **County without "County".** The county element is the county name
  alone. The generic word "County" MUST NOT appear in the standard
  chain, even when the source wording includes it. The source form
  survives in the original wording (Section 9.9.3), not in the chain.
- **Full if known.** Where every level is known, the standard
  display MUST show the full chain including country. It MUST NOT be
  truncated to city and state, and abbreviations MUST NOT be
  substituted for known full names in the standard display. A
  compact rendering that shortens the chain is a non-standard
  display and MUST make the full chain available on expansion.
- **Partial is allowed.** Where a level is not known, the chain
  shows the levels that are known and omits the rest: a known county,
  state, and country with no known city displays as "Lancaster,
  Nebraska, USA"; a known city and country only displays as
  "Lincoln, USA". A partial chain is conformant and MUST NOT be
  treated as an error.
- **Never invent.** A missing level MUST NOT be filled in from a
  same-named place, from coordinates, from a neighbouring place,
  from the modern jurisdiction, or from an upstream gazetteer row
  that has not been linked by a human. Placeholders such as
  "Unknown", "Unknown County", or an empty element MUST NOT be
  inserted into the chain. An abbreviation MUST be expanded only
  when the expansion is established by the source or by a cited
  assertion, never by guessing which jurisdiction an abbreviation
  denotes.
- **As of a year.** The chain is resolved as of the event year
  (Section 9.5). A gap or conflict in the jurisdiction assertions
  for that year MUST be reported with the competing assertions; the
  display MUST NOT fall back silently to the modern chain, and a
  partial chain produced by a gap MUST be distinguishable in the
  place-management view (Section 9.12) from a chain that is partial
  because the missing level is genuinely not recorded.
- The chain is derived, not stored as truth. A cached chain string
  MAY be stored for search or rendering, but it MUST be regenerated
  when a name or jurisdiction assertion changes, and it MUST NOT be
  exchanged as a substitute for the place GUID and its assertions.

#### 9.9.3 Original wording preserved verbatim

Every location assertion that comes from a source or from typed
researcher input MUST carry the original wording in an
`originalWording` field, preserved verbatim: character for
character as transcribed, including abbreviations, misspellings,
the word "County", punctuation, and any street address as written.

```json
{
  "type": "assertion",
  "id": "018f0000-0000-7000-8000-000000000040",
  "subject": "018f0000-0000-7000-8000-000000000041",
  "predicate": "birthPlace",
  "value": {
    "placeGuid": "018f0000-0000-7000-8000-000000000022",
    "originalWording": "Lincoln, Lancaster County, Neb."
  },
  "citations": ["018f0000-0000-7000-8000-000000000021"],
  "confidence": "supported",
  "assertedBy": "018f0000-0000-7000-8000-000000000004",
  "assertedAt": "2026-12-31T05:37:00-06:00"
}
```

- Standardisation adds the `placeGuid` link and the derived chain;
  it MUST NOT edit, expand, reorder, or replace `originalWording`.
  A transcription correction is a new assertion; the earlier wording
  is kept underneath (Section 7.3).
- A resolved location assertion MUST carry both the place GUID and
  the original wording where wording exists. An unresolved assertion
  carries the original wording with no `placeGuid`; that absence is
  the unresolved marker and MUST NOT be hidden by substituting a
  guessed GUID.
- Display SHOULD show the standard chain as the place and MUST make
  the original wording available beside it, so a reader can always
  see what the source actually said. Search MUST match on both the
  standard chain and the original wording.
- Original wording is subject to privacy masking like any other
  field (Sections 9.10 and 15.3): where it contains a private street
  address, a masked export MUST mask the wording with the address.
  Masking in an export MUST NOT alter the wording held locally.

### 9.10 Street Addresses

A street address is a separate structured field. It is never part of
a place name and never part of the jurisdiction chain.

#### 9.10.1 Address structure

Addresses are carried in an `addresses` array on the place record
for a place's own address, and by reference (`addressGuid`, with the
owning `placeGuid`) from a residence or occupancy assertion
(Section 9.11). The object shape is the same in both positions:

```json
"addresses": [{
  "id": "018f0000-0000-7000-8000-000000000050",
  "streetNumber": "123",
  "streetName": "Example Street",
  "unit": null,
  "postalCode": "00000",
  "placeGuid": "018f0000-0000-7000-8000-000000000022",
  "originalWording": "123 Example St.",
  "validFrom": {"date": "1950", "precision": "year",
                "calendar": "gregorian", "qualifier": "about"},
  "validTo": null,
  "privacy": "private",
  "citations": ["018f0000-0000-7000-8000-000000000021"],
  "confidence": "supported"
}]
```

| Field | Requirement |
|---|---|
| `id` | REQUIRED. Stable GUID for the address, so assertions can reference it. |
| `streetNumber`, `streetName`, `unit`, `postalCode` | Structured components. Each is OPTIONAL individually; at least one component or `originalWording` MUST be present. Absent components MUST NOT be invented. |
| `placeGuid` | The standard place record for the locality the address sits in. OPTIONAL only while unresolved; a GUID MUST NOT be guessed. |
| `originalWording` | The address exactly as recorded (Section 9.9.3). REQUIRED where source wording exists. |
| `validFrom`, `validTo` | Address period (Section 9.10.2). Date objects (Section 9.1); either side MAY be absent, meaning open-ended. |
| `privacy` | `private`, `public`, or `withheld` (Section 9.10.3). Absent means `private`; a Writer MUST emit it explicitly. |
| `citations`, `confidence` | As for any assertion (Section 7). Provenance inherits from the carrying record where not stated on the address itself. |

- Street components MUST NOT be prepended to a place name, inserted
  into the jurisdiction chain, or used to make two place names
  distinct. "123 Example Street, Lincoln, Lancaster, Nebraska, USA"
  is an address plus a chain, not a place name, and MUST NOT be
  stored or exchanged as one. Display MAY show the address on its
  own line or in its own field beside the chain, labelled as an
  address and subject to Section 9.10.3.
- A rendering to a format with a distinct address field MUST use
  that field. A rendering with no address field MUST report the
  address in its loss report (Section 17); it MUST NOT fold the
  address into a place string to avoid the loss.
- Two addresses that differ only in street number are two addresses
  on, or referencing, standard place records; they do not by
  themselves create two standard place records for the locality. A
  building or farmstead that is itself a researched location MAY be
  its own standard place record (kind `building` or `farm`) carrying
  the address, contained in its locality or parent place
  (Section 9.11).

#### 9.10.2 Historical address periods

An address is an assertion with a period. Street renames,
renumbering, postal-code changes, and rural-route conversions are
successive address assertions on the same place GUID, each with its
own `validFrom` and `validTo`. Successive addresses MUST coexist in
exchange; display picks the address valid as of the event date, and
a gap or overlap for that date MUST be reported rather than
resolved silently in favour of the modern address.

The address period (when that address form was in use) is distinct
from an occupancy period (when a person lived at the address,
Section 9.11). A person moving house is a new residence assertion;
it does not change the address. A street rename changes the address;
it does not move the person or the place. Neither period MUST be
inferred from the other, and an open-ended side MUST NOT be closed
by assumption.

#### 9.10.3 Address privacy

- **Private by default.** Every address is `private` unless
  explicitly classified otherwise. `private` means available to
  authorised local users and masked in every export, share, report,
  preview, search result, and public surface. A Reader MUST treat a
  missing `privacy` field on an address as `private`.
- **Living people.** The address of a living person, and any address
  whose disclosure would identify where a living person lives, MUST
  be masked in exports unless a consent record (Section 15.2)
  explicitly names that person, that address, and the export scope
  or purpose. Consent by a relative, a researcher, or another
  occupant does not substitute for the living person's own consent,
  and consent MUST be revocable, with revocation honoured by later
  exports. A historical address of a now-living person remains
  private on the same terms.
- **Masking is complete.** A masked export MUST remove the street
  number, street name, unit, and postal code; precise coordinates
  that identify the address; any `originalWording` containing them;
  and media references, filenames, or adjacency entries that would
  reveal them. The jurisdiction chain MAY remain where it does not
  itself identify the household; where it would, it MUST be masked
  further. Masking MUST be consistent on every surface
  (Section 15.3), including the places profile: a private address
  MUST NOT travel in a places file (Section 9.6) except under the
  explicit consent above, and its omission is reported by count
  only, never by content.
- **Public classification.** An address MAY be classified `public`
  only by an explicit assertion with its basis recorded — for
  example a historical address with no living occupant, or an
  institution's published address. Public classification MUST NOT be
  automatic on a person's death, because living co-occupants may
  remain; it is a reviewed decision, and `withheld` (not exchanged
  at all) remains available for the most sensitive addresses.
  Erasure of an address follows Section 15.6.

### 9.11 Container Locations

A place may contain other places. Containment is recorded by
`parentPlaceGuid` on the child place record: the GUID of its direct
containing place, or `null` or absent when it has none. Each
container and each contained place is its own standard place record
with its own GUID, kind, names, and assertions (Section 9.9.1);
ancestors are derived by walking `parentPlaceGuid` links, and only
the direct parent is stored.

```text
Example Cemetery            (kind: cemetery)
└── Section B               (kind: section)
    └── Lot 12              (kind: lot)
        └── Plot 4          (kind: plot)

Example Hospital            (kind: hospital)
└── Example Building        (kind: building)
    └── Ward 3              (kind: ward)
        └── Room 9          (kind: room)

Example Farm                (kind: farm)
├── Example Building        (kind: building)
└── North Field             (kind: field)
```

Churches, schools, and similar sites contain buildings and rooms
the same way. Kinds are open vocabulary (Section 9.2); the
hierarchies above are the starter shapes, not a closed list of
permitted parent and child kinds.

- **Container is not jurisdiction.** `parentPlaceGuid` records
  physical or organisational containment. A jurisdiction assertion's
  `parentPlace` records political or administrative parentage
  (Section 9.5). A plot's container parent is its lot; its
  jurisdiction chain is still city, county, state, country. A
  container MUST NOT be inserted into the jurisdiction chain, a
  jurisdiction MUST NOT be recorded as a container parent, and
  neither link MUST be derived from the other.
- **One direct parent.** A standard place record carries at most one
  `parentPlaceGuid`, the concluded direct container. Competing or
  historical containment (a renumbered section, a redrawn lot line)
  is recorded as assertions underneath the conclusion
  (Section 7.3), not as a second parent field.
- **Cycles are forbidden.** A place MUST NOT be its own container,
  directly or through any chain of `parentPlaceGuid` links. A
  writer MUST refuse to create a cycle; an importer MUST classify a
  record that would create one as `Invalid` in the import preview
  (Section 9.8) and write nothing for it; a validator MUST report
  every cycle by GUID. Traversal of a container hierarchy MUST
  terminate even on invalid input. The same acyclicity rule applies
  to jurisdiction parent links.
- **Dangling and tombstoned parents.** A `parentPlaceGuid` naming a
  missing record is a dangling reference: reported and held, never
  repaired by guessing a same-named container (Sections 5.2
  and 9.9.1). A child of a tombstoned container is reported for
  human decision; tombstoning a container MUST NOT silently delete
  or re-parent its children (Section 9.8).
- **Inherited jurisdiction display.** A contained place with no
  jurisdiction assertions of its own inherits its jurisdiction
  display through its container ancestors: resolution walks up
  `parentPlaceGuid` links to the nearest ancestor carrying
  jurisdiction assertions valid as of the stated year, then builds
  that ancestor's chain (Sections 9.5 and 9.9.2). The display shows
  the contained place, its container ancestors, then the chain:

  ```text
  Plot 4, Lot 12, Section B, Example Cemetery, Lincoln, Lancaster, Nebraska, USA
  ```

  Inheritance is resolution only. Jurisdiction assertions MUST NOT
  be copied onto the child, so a correction at the container
  corrects every descendant's display at once. Where a child carries
  its own jurisdiction assertion for a period, that assertion
  governs its display for that period, and a disagreement with the
  inherited chain MUST be flagged for review rather than silently
  preferred. A contained place likewise displays its container's
  address and coordinates only as inherited context, labelled with
  the container's precision and subject to address privacy
  (Section 9.10.3); inherited coordinates MUST NOT be presented as
  the child's own surveyed position.
- **Implausible nesting.** A validator SHOULD warn, but MUST NOT
  reject, when starter kinds nest implausibly (a plot containing a
  cemetery). Unknown kinds MUST be preserved and MUST NOT be
  rejected for nesting (Section 3.3).

#### 9.11.1 Media references on a container

Surveys, maps, photographs, and documents attach to the place they
depict by GUID, in a `mediaRefs` array on that place record. The
media item itself is a media record (Section 13), referenced by
GUID and content hash; the reference carries its role:

```json
"mediaRefs": [{
  "mediaGuid": "018f0000-0000-7000-8000-000000000060",
  "role": "survey",
  "validFromYear": 1960, "validToYear": null,
  "citations": ["018f0000-0000-7000-8000-000000000021"],
  "confidence": "supported"
}]
```

- `role` is open vocabulary; `survey`, `map`, `photo`, `document`,
  `plan`, and `aerial` are the starter set. An optional
  `mediaRegionGuid` MAY name the region of the media item that
  depicts this place (Section 13). Period fields date the survey,
  map, or photograph, so a container view can show the plat as of a
  burial year rather than only the modern plat.
- A reference SHOULD be attached at the highest container it
  depicts — a cemetery survey on the cemetery, a section map on the
  section, a marker photograph on the plot. Descendants inherit
  access to ancestor media through the container chain; the
  reference MUST NOT be copied onto every descendant. A container
  view aggregates media from the container, its ancestors, and its
  descendants, each labelled with the GUID of the place it is
  attached to.
- Rights, licence, and privacy travel with the media item
  (Sections 13 and 15.3). A survey or photograph that identifies a
  living person's plot, home, or occupancy masks with that privacy
  class in every surface and export.

#### 9.11.2 Burials and occupants linked by GUID

Burials and occupants link people to places by GUID, as assertions
(Section 7), never by name:

```json
{
  "type": "assertion",
  "id": "018f0000-0000-7000-8000-000000000070",
  "subject": "018f0000-0000-7000-8000-000000000041",
  "predicate": "burialPlace",
  "value": {
    "placeGuid": "018f0000-0000-7000-8000-000000000071",
    "originalWording": "Lot 12, Example Cemetery"
  },
  "citations": ["018f0000-0000-7000-8000-000000000021"],
  "confidence": "supported",
  "assertedBy": "018f0000-0000-7000-8000-000000000004",
  "assertedAt": "2026-12-31T05:37:00-06:00"
}
```

- `burialPlace` links a person to the most specific place the
  evidence supports — plot where known, otherwise lot, section, or
  cemetery. A more specific container MUST NOT be invented to fill
  the hierarchy. Competing burial assertions coexist; a reinterment
  is a further assertion with its own period, not an overwrite.
- `occupancyPlace` links a person to a place they occupied —
  resident, tenant, owner, patient, student, or another stated
  `role` in the assertion value — with an occupancy period and,
  where applicable, an `addressGuid` (Section 9.10). Residence is
  occupancy with role `resident`. The occupancy period is the
  person's, distinct from the address period (Section 9.10.2).
- A container view derives its burials and occupants by collecting
  assertions whose `placeGuid` is the container or any descendant,
  labelling each as direct or descendant and naming the descendant
  place. A cached list of person GUIDs on a place record MAY be
  kept for rendering, but it is derived data: the assertions govern,
  and a cache that disagrees with them is a defect to rebuild, not a
  second source of truth.
- Living occupants, and living owners of reserved plots, mask with
  their privacy class (Section 15.3); a container view MUST NOT
  reveal a living occupant through a burial or occupancy list, a
  count, or an adjacency entry.

#### 9.11.3 Adjacency within a container

Adjacency is recorded in an `adjacencyRefs` array on a place
record, referencing the neighbouring place by GUID:

```json
"adjacencyRefs": [{
  "placeGuid": "018f0000-0000-7000-8000-000000000072",
  "relation": "adjacent",
  "basis": "cemetery survey",
  "validFromYear": null, "validToYear": null,
  "citations": ["018f0000-0000-7000-8000-000000000021"],
  "confidence": "supported"
}]
```

- `relation` is open vocabulary; `adjacent`, `northOf`, `southOf`,
  `eastOf`, and `westOf` are the starter set. `basis` states how
  adjacency is known — survey, sexton record, map, site visit, or
  another stated source — with citations and confidence as for any
  assertion. A period MAY bound adjacency where lots were redrawn.
- Adjacency is within a container: the two places SHOULD share the
  same direct `parentPlaceGuid` (two plots in one lot, two lots in
  one section, two fields on one farm, two rooms on one ward).
  Adjacency across sub-containers MUST name the common container
  ancestor in a `commonContainerGuid` field, or be recorded between
  the sub-containers themselves; an adjacency entry whose places
  share no container ancestor MUST be flagged for review.
- `adjacent` is symmetric and the directional relations have
  inverses (`northOf` / `southOf`, `eastOf` / `westOf`). An entry is
  stored once, on either place, and the reciprocal is derived for
  display; a stored reciprocal that contradicts the derived one is
  a conflict to report, not a second fact. A place MUST NOT be
  adjacent to itself.
- Adjacency is research evidence (Section 11): neighbouring burials
  and neighbouring households corroborate, capped so that adjacency
  alone cannot manufacture proof of kinship. It converts to
  assertions with provenance; it never decides a conclusion
  directly.

#### 9.11.4 Person-card link and the container view

A location shown on a person card — burial, residence, occupancy,
birth, death, or any other place assertion — is a link carrying the
place GUID, with a label derived from the standard display
(Sections 9.9.2 and 9.11) and masked where privacy requires. The
link target is the GUID, never the label text.

Activating the link MUST open the container view for that place:
the place centred in its container hierarchy, with breadcrumb
ancestors by GUID, showing as applicable:

- the standard jurisdiction chain as of the relevant year, the
  original wording, and the address where the viewer is authorised
  to see it (Section 9.10.3);
- child places, and the path from the top container down to the
  linked place;
- surveys, maps, photographs, and documents from the place, its
  ancestors, and its descendants (Section 9.11.1);
- burials and occupants, direct and descendant, linked by GUID
  (Section 9.11.2); and
- adjacency entries within the container (Section 9.11.3), each
  neighbour itself a GUID link into the same view.

Where the linked place is a leaf (a plot, a room, a field), the
view shows it in its container context, not in isolation. Where the
linked place has no container, the view is that place itself. A
dangling GUID MUST be shown as unresolved, a merged GUID MUST
resolve to its survivor (Section 5.2), and a tombstoned GUID MUST
show its tombstone state; none of these MUST be repaired by
searching for a same-named place. A masked living address MUST NOT
be revealed by the link label, the view, or any count or filename
within it.

### 9.12 Place-Management Tool and the Shared Places Store

Place management is a separate tool from the genealogy program: a
distinct application or process whose work is the places store
itself — standardising unresolved strings, merging duplicate
standard records, editing container hierarchies with cycle
prevention, maintaining jurisdiction chains as of a year, addresses
and their privacy, media and adjacency references, import preview
(Section 9.8), validation (Section 9.13), and places export in full
and local scope (Section 9.6). Separation is of tools, not of data.

- **One shared store.** The place-management tool and the genealogy
  program MUST share one FREX places store: the canonical
  `places.jsonl` record stream (Section 9.6) and its SQLite working
  store, kept in step transactionally. Both tools open the same
  store, in the same GUID namespace, under the same tombstone,
  licence, and privacy rules. An edit committed in either tool is
  the same record in the other, visible without export, import, or
  reconciliation between copies. A genealogy program MUST NOT keep a
  private divergent place table; any cache it keeps is derived from
  the shared store and invalidated by the store's change counter or
  equivalent version marker.
- **JSONL canonical, SQLite working.** `places.jsonl` is the
  canonical record stream and the exchange form. The SQLite store
  is the shared local working and index form of the same records;
  its schema is an implementation choice, not part of this standard
  (Section 4.5). Every field of every place record — including
  unknown fields and unknown place kinds (Section 3.3),
  `parentPlaceGuid`, addresses, media references, and adjacency
  references — MUST round-trip losslessly between the SQLite store
  and `places.jsonl`. A field that exists only in SQLite and cannot
  be emitted to JSONL is non-conformant. The SQLite store MUST be
  rebuildable from `places.jsonl`; where the two diverge, the tool
  MUST stop, report the divergence by GUID, and treat the JSONL
  stream as governing until a human decides otherwise.
- **Concurrent use.** Both tools MAY hold the store open at once.
  Writes MUST be transactional, with locking or an equivalent
  mechanism so that a container re-parenting, a merge, or an address
  privacy change commits whole or not at all. A write based on a
  stale record version MUST be reported as a per-record conflict
  (Section 5.2), never applied as a silent last-write overwrite —
  and never as an overwrite of the local overlay by reference data
  (Section 9.4). The import preview and per-GUID approval rules of
  Section 9.8 apply in the place-management tool exactly as in the
  genealogy program.
- **Same rules in both tools.** Standardisation, chain derivation,
  address privacy, container inheritance, and validation MUST
  produce the same result in the place-management tool and in the
  genealogy program for the same store state. A place standardised
  in one tool MUST NOT need re-standardising in the other, and
  neither tool MUST present a private address, a guessed chain
  level, or a container as a jurisdiction that the other would mask,
  omit, or separate.

### 9.13 Location Conformance and Validation

Conformance claims for location features name the feature in
addition to the class in Section 3.1: **location-standard**
(Sections 9.9–9.10), **container-location** (Section 9.11), and
**place-manager** (Section 9.12). A Writer claiming
location-standard MUST emit one standard record per distinct place,
derived chains, preserved original wording, and structured private-
by-default addresses as specified. A Reader claiming
container-location MUST resolve container ancestry, inherited
jurisdiction display, media, burials and occupants, and adjacency
by GUID, and MUST provide the person-card container view where it
presents person cards. A place-manager MUST satisfy Section 9.12,
including lossless JSONL/SQLite round-trip and transactional
sharing with the genealogy program. An implementation that does not
claim these features MUST still preserve the fields verbatim
(Section 3.3) and MUST report them in the loss report of any
rendering that cannot carry them (Section 17).

A Validator MUST implement the following location rules, grouped
with capped examples and no raw private address text in messages
(Section 21). Rules marked error are conformance failures; warnings
are reported for human review and MUST NOT be auto-repaired.

| Rule | Level | Check |
|---|---|---|
| L-01 | error | Duplicate standard records: candidate duplicates of one place flagged for human merge decision, never auto-merged; merged GUIDs resolve to the survivor (Section 9.9.1). |
| L-02 | error | Jurisdiction chain: county element carries no "County"; known levels all present including country; no placeholder or invented level; partial chains accepted (Section 9.9.2). |
| L-03 | warning | Chain completeness: missing levels and as-of gaps or conflicts reported distinctly; no silent modern fallback (Sections 9.5 and 9.9.2). |
| L-04 | error | Original wording: present where source wording exists, preserved character for character through standardisation, import, and re-export; unresolved assertions carry wording with no guessed GUID (Section 9.9.3). |
| L-05 | error | Address separation: structured components present in `addresses` or by `addressGuid`; no street component in a place name or jurisdiction chain; rendering without an address field loss-reports the address (Section 9.10.1). |
| L-06 | error | Address privacy: absent `privacy` treated as `private`; living-person addresses masked in exports absent explicit consent naming person, address, and scope; masking complete across wording, coordinates, media, and counts (Section 9.10.3). |
| L-07 | error | Address periods: `validFrom` not after `validTo`; successive addresses coexist; as-of gaps and overlaps reported; address period not inferred from occupancy period (Section 9.10.2). |
| L-08 | error | Container integrity: at most one `parentPlaceGuid`; no self-parent and no cycle in container or jurisdiction links; dangling and tombstoned parents reported, children not silently re-parented (Section 9.11). |
| L-09 | error | Container/jurisdiction separation: no container in a jurisdiction chain, no jurisdiction as a container parent; inherited display resolves through the nearest ancestor with jurisdiction assertions as of the year, without copying assertions to the child (Section 9.11). |
| L-10 | warning | Implausible starter-kind nesting and child jurisdiction assertions disagreeing with the inherited chain (Section 9.11). |
| L-11 | error | Media references: `mediaGuid` resolves or is reported dangling; role present; attachment labelled by place GUID in aggregation; privacy and licence honoured (Section 9.11.1). |
| L-12 | error | Burial and occupancy links: person and place referenced by GUID; specificity not invented; competing and reinterment assertions kept; living occupants masked in lists and counts (Section 9.11.2). |
| L-13 | error | Adjacency: neighbour by GUID, never self; same-container or named common container; symmetric and inverse relations consistent; basis, citations, and confidence present (Section 9.11.3). |
| L-14 | error | Person-card link: target is the place GUID; container view shows hierarchy, media, burials and occupants, and adjacency; dangling, merged, and tombstoned GUIDs handled without name guessing; masked addresses not revealed (Section 9.11.4). |
| L-15 | error | Shared store: one store and GUID namespace for place-management tool and genealogy program; lossless `places.jsonl`/SQLite round-trip including unknown fields; divergence reported with JSONL governing; concurrent writes transactional with per-record conflicts (Section 9.12). |

### 9.14 Geocoding and Bulk Place Management

Coordinates are assertions, not bare fields: each carries latitude,
longitude, `precision` (`exact`, `address`, `place`, `locality`,
`county`, `state`, `country`, `unknown`), source, asserted date and
by whom, confidence, and provider plus provider identifier where
applicable. Competing coordinate assertions coexist; the displayed
coordinate is the accepted conclusion over them (Section 7), and a
new geocode MUST NOT silently overwrite an existing conclusion.

Bulk geocoding is preview-first, like places import (Section 9.8):
candidates are listed with score, reasons, precision, and whether
applying would overwrite existing coordinates. Applying requires
approval naming each place GUID; overwriting additionally requires
approval naming that GUID for overwrite. There MUST NOT be a blanket
"approve all overwrites" approval.

Providers are offline or user-supplied first: a downloaded reference
base (for example GeoNames or GNIS) or the local reference layer,
matched by upstream identifier, then name plus jurisdiction. An
online provider MAY be used only when the researcher explicitly
chooses it for that batch, under that provider's terms, with origin
marked (Section 15.5). A living person's private address MUST NOT be
sent to any provider, online or otherwise, and MUST NOT be used as a
geocode query; private places match by name and jurisdiction only,
are flagged private in preview, and their coordinates mask with the
address in exports (Section 9.10.3).

Bulk place management MUST NOT require one-at-a-time editing for
routine cleanup. A place-manager SHOULD provide paged or virtualized
search over large lists, duplicate candidates with merge preview
(Section 9.9.1; merge only by human decision, loser tombstoned as
duplicate, children reparented, names/jurisdictions/references
unioned), batch standardisation of typed strings with unresolved
strings reported and no GUID guessed, a flattened container tree,
and keyboard navigation for list work.

### 9.15 Event Location Edit Propagation and Investigation Guidance

Editing a location at one event — the common case, as in desktop
programs that ask whether other events using the same location
should also update — MUST be preview-first and researcher-decided.
An **event place use** is one event's location occurrence: person,
event role, year where known, current place GUID where resolved,
typed location string and original wording (Section 9.9.3), and
address/coordinate assertions where present.

- **Show every candidate.** When a location is edited at an event
  (reassigned to another standard record, or the record's fields
  corrected), the tool MUST list every other use that may need the
  same update, classified by match: same place GUID, identical
  typed string, typed string standardising to the same GUID
  (**exact matches**), and same city name on a different record or
  chain (**near variants**). Each listed use shows person, event,
  year, match reason, and before/after chains as of that event's
  year. Uses matching none of these MUST NOT be listed or touched.
- **Per-item, all, or none.** The researcher chooses for each
  listed use individually, or all exact matches, or none beyond the
  source event. Exact matches MAY default selected; near variants
  MUST NOT default selected and MUST NOT be swept up by "all" —
  a near variant updates only when explicitly named. Nothing
  propagates without this decision; there is no silent
  edit-everywhere.
- **Declining really declines.** Where the edit corrects fields of
  a shared standard record and some exact uses decline, declined
  uses MUST keep the old values: the tool pins them to a legacy
  copy of the record (new GUID, split recorded in its note) rather
  than letting the shared-record edit reach them anyway. Original
  wording on every use is preserved untouched by propagation.
- **Investigation guidance.** Each listed use, and any
  place/event pairing on request, SHOULD carry warnings that flag
  what warrants investigation before accepting, each with severity
  (`info`, `investigate`, `strong`), a plain message, guidance
  naming what to check, and related place GUIDs. At minimum:
  - `same-name-cities-in-state`: several places of this name in
    one state; check the county on the source against each.
  - `city-county-far-apart`: city coordinates far from its county
    record (reference thresholds 80 km investigate, 160 km strong
    — opposite side of the state); usually the wrong same-name
    city or wrong county.
  - `county-mismatch` / `state-mismatch`: typed chain disagrees
    with the record chain.
  - `jurisdiction-not-at-date` / `jurisdiction-newly-formed` /
    `historical-name-at-date`: no jurisdiction period covers the
    event year, the jurisdiction was newly formed, or the place
    bore another name then (Section 9.5).
  - `coordinates-far`: event coordinates far from the record
    (25 km investigate, 100 km strong), nearest same-name
    candidates named.
  - `address-place-mismatch` / `address-period-mismatch`:
    address wording or period disagrees with the place/event;
    private address text MUST NOT appear in warning messages.
  - `container-jurisdiction-mismatch`: container chain county
    differs from the place county (Section 9.11).
  Warnings advise; they MUST NOT auto-repair, block an edit the
  researcher confirms, or be suppressed from the preview.
  Thresholds are implementation defaults and SHOULD be stated
  where the warnings are shown.

Location rules L-16–L-20 extend Section 9.13:

| Rule | Level | Check |
|---|---|---|
| L-16 | error | Event edit propagation is preview-first: all exact matches and near variants listed with match class, reason, before/after as of event year; no unlisted use touched (Section 9.15). |
| L-17 | error | Selection is per-item, all-exact, or none; near variants never default-selected and never included by "all"; no silent propagation (Section 9.15). |
| L-18 | error | Declined exact uses keep old values via legacy-copy pinning on shared-record field edits; original wording preserved on every use (Section 9.15). |
| L-19 | warning | Investigation guidance present per listed use: same-name cities, city/county distance, county/state mismatch, jurisdiction/name as of date, coordinate distance, address mismatch, container mismatch — severity, message, guidance, related GUIDs (Section 9.15). |
| L-20 | error | Warning messages carry no private address text; guidance never auto-repairs or blocks a confirmed edit (Sections 9.10.3, 9.15). |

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
| V-16 | Location standard: one standard place record per distinct place, candidate duplicates flagged not auto-merged; jurisdiction chain city, county without "County", state, country — full where known, partial accepted, no invented or placeholder level; original wording preserved verbatim, unresolved wording carrying no guessed GUID (Sections 9.9 and 9.13, rules L-01–L-04). |
| V-17 | Street addresses: structured field separate from place name and jurisdiction chain; historical address periods valid and coexisting; private by default, living-person addresses masked in exports absent explicit consent, masking complete across wording, coordinates, media, and counts (Sections 9.10 and 9.13, rules L-05–L-07). |
| V-18 | Container locations: single `parentPlaceGuid`, no self-parent or cycle, dangling and tombstoned parents reported; container distinct from jurisdiction; child jurisdiction display inherited through the container without copying assertions (Sections 9.11 and 9.13, rules L-08–L-10). |
| V-19 | Container links by GUID: survey, map, photo, and document media references resolve; burials and occupants linked by person and place GUID with living occupants masked; adjacency within a container, never self, symmetric and inverse relations consistent (Sections 9.11 and 9.13, rules L-11–L-13). |
| V-20 | Location implementation conformance where claimed: person-card GUID link opens the container view (hierarchy, media, burials and occupants, adjacency) without revealing masked addresses; separate place-management tool and genealogy program share one places store with lossless `places.jsonl`/SQLite round-trip and transactional concurrent writes (Sections 9.11.4, 9.12, and 9.13, rules L-14–L-15). |
| V-21 | Event location edit propagation: preview lists exact matches and near variants with before/after and investigation warnings; per-item/all-exact/none selection, variants explicit-only, declined uses pinned to legacy copy, original wording preserved, no private address text in warnings (Section 9.15, rules L-16–L-20). |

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
11. **Location standard.** One standard place record per distinct
    place, referenced by GUID everywhere; jurisdiction chain city,
    county without "County", state, country — full where known,
    partial where not, never completed by invention; original
    wording preserved verbatim beside the standard chain; street
    address a separate structured field, never part of the place
    name or chain, private by default with living-person addresses
    masked in exports absent explicit consent, and historical
    address periods kept as successive assertions (Sections 9.9
    and 9.10).
12. **Container locations.** A place may contain places through
    `parentPlaceGuid` (cemetery, section, lot, plot; church,
    hospital, or farm, building, ward, room, field); containment is
    distinct from jurisdiction, cycles are forbidden, and a child
    inherits its jurisdiction display through its container.
    Survey, map, photo, and document media, burials and occupants,
    and adjacency within the container all link by GUID, and a
    person-card location link carries the place GUID into the
    container view (Section 9.11).
13. **Separate place tool, one shared store.** Place management is
    a separate tool from the genealogy program, but both share one
    FREX places store — canonical `places.jsonl` with its SQLite
    working store, one GUID namespace, lossless round-trip, and
    transactional concurrent writes. Separation is of tools, not
    of data (Section 9.12).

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
