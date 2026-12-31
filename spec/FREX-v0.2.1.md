# Family Research Exchange (FREX) — Draft Standard v0.2.1

*Drafted 30 Dec 2026, updated 31 Dec 2026, for the project author's
genealogy program. A research exchange format, not a tree dump.
GEDCOM 5.5.1 / 7.0 are import/export renderings; FREX is the lossless
research record. Name FREX is a placeholder pending trademark
clearance (§16). v0.2 is unchanged; v0.2.1 adds only the places
profile and local location exchange below — no v0.2 decision is
reversed.*

## Changelog v0.2 → v0.2.1

- **Places profile + local sub-level location exchange (project author,
  31 Dec 2026)** (§3, §7.1–§7.7): fifth profile `places`; reference
  base layer vs local overlay additions; historical names;
  jurisdiction-as-of assertions; JSONL sharing (full places or
  local-only sub-level); per-record source/licence; tombstones;
  preview-first import with conflict approval per exact GUID.
- Conformance/validator (§15) and legal (§13) updated for places.
  All other v0.2 text and decisions stand as written.

## Changelog v0.1 → v0.2

- Consolidated: v0.1 §§1–12 plus appended §13 (name/legal), §14
  (genogram + DNA overlay + pure genogram profile) and §15
  (vendor-direct) merged into one numbered spec; appendices removed.
- **Profiles formalised** (§3): full, facts-only, pure genogram,
  DNA-only. A container declares its profile; importers must not invent
  data outside it.
- **Consent rule stated explicitly** (§13): two researchers who both
  consent may exchange even under the strictest governance; consent
  records travel in the container. Third-party privacy/kit consent
  cannot be waived by the exchanging pair.
- **Genogram first-class** (§10): full professional symbol/union/
  emotional/medical/household/annotation records, DNA matching overlay,
  cards and symbols complementary (combined mode), pure genogram profile.
- **Vendor-direct is the preferred ingest path** (§14): TMG, FTM,
  RootsMagic, Family Historian readers; GEDCOM is fallback. Loss
  reports travel in the container.
- **Protected containers** (§2): password-protected zip (ZipCrypto /
  WinZip AES) and FTM backup; passwords never stored or exchanged.
- **GUID conflict cases** (§4) and **conformance levels** (§15) made
  normative. Open questions (§17) now carry a recommendation each.
- **Social relationship naming (project author, 30 Dec 2026)** (§6.1):
  relationship type is open vocabulary, not a closed enum. Social-group
  kinship terms are first-class, community-defined, preserved round-trip,
  never forced onto blood terms.

## 1. Why

GEDCOM was designed to move a finished tree between programs. Research
does not work that way:

- Identity is unstable: xrefs renumber on every export, so nothing can
  be tracked across files, syncs, or collaborators.
- Facts overwrite each other: a disputed date, a second candidate
  father, a hypothesis — the format holds one value, so the losing
  claim is lost.
- DNA has no home: kits, cM, segments, shared matches, placements are
  squeezed into notes/custom tags that exporters strip.
- Research state is invisible: placed vs accepted, possible-only,
  brick walls, negative searches, work already done cannot be
  exchanged, so collaborators redo each other's work.
- Vendor files hold more than GEDCOM carries: TMG tags/witnesses/flags,
  FTM media/custom facts, RootsMagic DNA/places, Family Historian
  witnesses/fact sets. A GEDCOM round-trip is lossy by construction.

FREX fixes those five things first. Everything else is secondary.

## 2. Container

- One zip archive, extension `.frex`, media type
  `application/vnd.frex+zip`.
- Required entries:
  - `manifest.json` — format version, profile (§3), producer, created,
    counts by record type, checksums, privacy declaration (§13),
    consent summary, loss reports (§14).
  - `graph.jsonl` — one JSON object per line, one record per line,
    streamable at any size (a 136,000-person tree must never require
    loading whole).
  - `media/` — photos/documents, referenced by content hash.
  - `sources/` — source images/pages, referenced by content hash.
- Optional entries: `gedcom.ged` (GEDCOM 7 rendering for legacy tools,
  §15), `changelog.jsonl` (§12), `legend.json` (genogram medical
  pattern legend, §10 — required when medical patterns present),
  `places.jsonl` (place records, §7 — required in the `places`
  profile, where it may be the only record entry; a standalone
  places exchange may also be a bare `.jsonl` file whose first line
  is the places header, §7.5).
- UTF-8 everywhere. No line-length limits. No ANSEL. Dates ISO 8601
  with explicit precision and calendar (§7).
- **Protected container**: the zip may be password-protected
  (traditional ZipCrypto or WinZip AES 128/192/256). Entry names/sizes
  may be listable without the password; content is not. Readers prompt
  for the password, hold it only in a clearable buffer, never log,
  store, or exchange it, and clear it after use. Wrong/missing
  password = clear error, nothing imported (full decrypt + CRC/auth
  check before parsing). A plain `--password` command-line argument
  must be refused (shell-history/process-list leak); environment
  variable or masked prompt only. Re-export is plain unless protection
  is explicitly requested — never silently re-protected, and the
  report says so. The same rules apply when reading protected vendor
  containers (protected zip GEDCOM, FTM `.ftmb` backup).

## 3. Profiles

The manifest declares exactly one profile. Records outside the profile
must not be present; importers must not invent data the profile omits.

- **Full** — everything: people, assertions, relationships, sources,
  media, DNA, genogram, research state, changelog.
- **Facts-only** — graph records and citations, no media/source images.
  Always producible from a full container (facts are not copyrightable;
  transcriptions/photos may be, §13). The safe default for sharing.
- **Pure genogram** — genogram records only (§10): symbols, unions,
  emotional lines, medical patterns + legend, households, annotations,
  with person stubs (GUID, symbol kind, birth/death years, living
  masked) and no tree, sources, or DNA. For clinical/social-work
  exchange where the diagram is the record and the genealogy is not.
  An importer must not invent genealogy from a genogram-only file.
- **DNA-only** — kits, match observations, segments, placements,
  reconstructed kits, done-state, with person stubs (GUID, display
  name or masked, kit links) and no full tree. For exchanging match
  work between collaborators who already share the tree by GUID.
- **Places** — place records only (§7): reference-base places and/or
  the local overlay, historical names, jurisdiction-as-of assertions,
  upstream cross-references, tombstones. No people, assertions about
  people, or DNA. Two exchange scopes (§7.5): *full places* (reference
  + local, each record carrying its source/licence) and the *local
  sub-level* (local overlay additions only — the default for sharing,
  because it carries the sharer's own work and no third-party base
  data beyond upstream IDs). An importer must not invent people or
  events from a places file, and must not treat a local-only file as
  a complete gazetteer.

## 4. Identity and GUID conflicts

- Every record — person, family, event, source, citation, kit, segment,
  place, assertion, genogram record — carries a permanent GUID
  (UUIDv7 preferred: sortable, time-ordered). GUIDs never change, are
  never reused.
- Importers must preserve GUIDs. A program that renumbers identity is
  not FREX-conformant.
- Same name is never identity. Two kits, two people, two places with
  the same name are different records until a human or a stated rule
  merges them, and the merge is recorded.
- Vendor-direct import derives stable GUIDs from vendor IDs, so
  re-import of the same vendor file keeps identity (§14).

Conflict cases, handled by case, never by auto-merge:

1. **Same GUID, same record** — normal sync; changelog (§12) decides
   newest; if both sides changed it, per-record conflict is reported,
   not whole-file failure.
2. **Same GUID, different people** — collision or bad import. Validator
   flags it; both records are kept; one receives a new GUID with the
   old kept as alias/`mergedFrom`; a human decides. Never auto-merge.
3. **Different GUIDs, same person** — duplicate merge keeps the
   survivor GUID; the losing GUID stays in `mergedFrom` and still
   resolves; assertions from both survive.
4. **GUID referenced, record missing** — dangling reference reported;
   a later changelog record may resolve it. Not an error that blocks
   import of the rest.

UUIDv7 makes accidental collision effectively impossible; conflicts in
practice mean duplicates or bad imports, and they stay visible.

## 5. Assertions, not facts

The unit of exchange is the **assertion**: a claim, with its evidence.

```json
{"type":"assertion","id":"…","subject":"person-guid","predicate":"birthDate",
 "value":{"date":"1829-02-07","precision":"day","calendar":"gregorian"},
 "citations":["citation-guid"],"confidence":"proven|supported|hypothesis|possible|disproved",
 "assertedBy":"researcher-guid","assertedAt":"2026-12-29T23:34:00-06:00",
 "note":"…"}
```

- Conflicting assertions coexist. Display picks a preferred assertion;
  exchange never deletes the others.
- `disproved` assertions are kept, with the disproof cited — so the
  next researcher does not re-add a disproved birth father.
- Every assertion names who asserted it and when. Anonymous facts are
  allowed only as `confidence:"possible"` imports from legacy/vendor
  files, marked with their origin file and vendor ID where present.
- Genogram claims (symbol kind, emotional lines, conditions) are
  assertions with the same provenance (§10).

## 6. People, families, relationships, birth events

- Person: GUID, name assertions (birth, married, adopted, display —
  each typed, none assumed), sex/gender assertions, living flag
  computed, not stored as truth.
- Relationship is a record, not a pointer pair:
  `{"type":"relationship","kind":"biological|adoptive|foster|step|legal|guardian|spouse|partner|<open vocabulary, §6.1>", …}`
  A child may have several parent relationships of different kinds at
  once. DNA math uses biological only; display may show any kind;
  biological vs legal is shown distinctly (icons/line styles), and the
  legal view never changes DNA math.
- Birth event is a record grouping siblings: single / twin / triplet…,
  zygosity `monozygotic|dizygotic|polyzygotic|mixed|unknown`. Unknown
  is first-class; zygosity is never guessed. Multiple births are
  always called out (identical bar / fraternal V / unknown dashed + `?`
  in genogram rendering).

### 6.1 Social-group relationship naming — open vocabulary (project author, 30 Dec 2026)

FREX does not limit relationships. Relationship type is **open
vocabulary, not a closed enum**: the kinds in §6 are a starter set for
DNA/legal math, not the permitted set. FREX actively supports social
groups naming their own relationships, in their own terms.

- **Social kinship is first-class**, alongside biological and legal —
  e.g. clan, tribe, moiety, sept, house, whānau, godparent,
  compadre/comadre, milk kin, sworn kin (blood brother/sister),
  fictive kin, clan mother, house father, elder, initiation kin,
  adoption into a clan/house, namesake kin. The list is illustrative,
  never exhaustive; a term needs no FREX approval to be exchanged.
- **Community-defined terms**: a relationship term record carries the
  term as written, language and locale/community (BCP 47 + free-text
  community name), gloss/definition if the source gives one, and who
  uses the term. The same spelling in two communities is two terms
  until a human equates them — same name is never identity (§4).
- **Term as asserted**: the term is an assertion (§5) — asserted by a
  source, a community, or a researcher, with citations and confidence.
  "Called uncle in the community" exchanges as exactly that, not
  silently upgraded to a blood uncle or downgraded to a note.
- **Multiple concurrent terms**: one pair of people may carry several
  relationship records at once, in different layers and vocabularies —
  biological cousin, clan brother, and godparent simultaneously.
  None overwrites another; display picks, exchange keeps all.
- **Layers stay distinct**: biological, legal, and social layers are
  separate records with separate provenance. DNA math uses biological
  only (§6); social/legal terms never feed cM expectation, and a
  biological finding never deletes or renames a social term.
- **No forced mapping**: a social term must not be mapped onto a blood
  term (or any §6 kind) to make it fit. An optional, explicitly
  labelled *approximate equivalent* may be recorded for display/search,
  marked approximate with its basis; the original term remains the
  record. GEDCOM rendering of unmappable terms goes in the loss
  report (§15), never into a guessed `FAM` link.
- **Unknown terms preserved round-trip**: a reader that does not
  recognise a term must preserve it verbatim — term, language, locale,
  gloss, provenance — through import, storage, and re-export. Dropping,
  translating, or normalising an unknown relationship term is
  non-conformant, at every conformance level (§15). Group membership
  (clan/tribe/house/whānau as a group record with member relationships)
  exchanges the same way: the group names itself.

## 7. Dates and places

- Date: ISO 8601 value + `precision` (day/month/year/decade/century) +
  `calendar` (gregorian/julian/hebrew/french-republican/…) + qualifier
  (`exact|about|before|after|between`) + optional phrase.
- A date range is two endpoints, not a string. Open-ended periods
  (`from 1870`, `to 1880`) are endpoints with one side absent.
- Private/withheld dates are a typed value, not a fake date.
- Place: GUID record with full political-boundary chain including
  country, county name without "County" ("Lincoln, Lancaster,
  Nebraska, USA"), coordinates, and name assertions over time. One
  record referenced everywhere — fixed once, fixed everywhere.
  Assertions, FAN links, and burials reference the place GUID, not a
  place string, so a rename or jurisdiction correction applies
  everywhere at once. The place model, its two layers, and its
  exchange format are §7.1–§7.7.

### 7.1 Place record

```json
{"type":"place","id":"place-guid","layer":"reference|local",
 "kind":"populated|county|state|country|cemetery|church|farm|school|historical|<open vocabulary>",
 "names":[{"name":"Quincy","kind":"current|historical|variant",
   "validFromYear":null,"validToYear":null,"language":"en",
   "citations":["citation-guid"],"confidence":"supported"}],
 "jurisdictions":[{"parentPlace":"place-guid-or-null",
   "parentUpstream":{"system":"geonames","id":"…"},
   "validFromYear":1825,"validToYear":null,
   "citations":["citation-guid"],"confidence":"supported"}],
 "coordinates":{"lat":39.93,"lon":-91.41,"precision":"place"},
 "upstreamIds":[{"system":"geonames|gnis|getty-tgn|familysearch|wikidata|<other>","id":"…"}],
 "source":"geonames|gnis|local|<other>","licence":"CC-BY-4.0|public-domain|<sharer terms>",
 "privacy":"public|masked|withheld",
 "assertedBy":"researcher-guid","assertedAt":"2026-12-31T05:37:00-06:00"}
```

- Kind is open vocabulary, like relationship type (§6.1): the listed
  kinds are a starter set. Unknown kinds are preserved verbatim
  round-trip; dropping or normalising them is non-conformant.
- Same name is never identity (§4): two places called Quincy, two
  cemeteries with one name, are different GUIDs until a human merges
  them, merge recorded with `mergedFrom`.
- Display chain is derived, not stored as truth: name + jurisdiction
  chain as-of a stated year (§7.4), county without "County", full
  chain including country. A typed string ("Quincy, Adams County,
  IL") standardises to the chain ("Quincy, Adams, Illinois, USA")
  only by resolving to a place GUID; an unresolved string stays a
  string assertion, never a guessed GUID.

### 7.2 Reference base layer

- Reference places come from an external gazetteer base imported
  from user-supplied files — e.g. GeoNames TSV (with its admin1/
  admin2 code files for state/county names), GNIS pipe-delimited —
  or cross-referenced by ID to Getty TGN, FamilySearch Places,
  Wikidata, or another named system. No scraping: import routes are
  the base's own download/API terms, marked with origin (§13).
- The reference layer is **read-only in place**. Re-importing a newer
  base updates reference rows in place under the **same GUID**
  (stable derivation from upstream system + ID, or a stored mapping
  that survives re-import), and reports added/changed/removed counts.
  A base row removed upstream is reported, not silently deleted
  while local records or assertions reference it.
- Upstream IDs are cross-references, not identity: a place may carry
  several `upstreamIds`, and one upstream ID resolving to two local
  GUIDs is a conflict to report, never an auto-merge. Unresolved
  cross-reference rows are reported by name/ID, never guessed.
- Reference data is modern-biased by construction. It is a base to
  build on, not historical truth: a modern county assignment does
  not override a jurisdiction-as-of assertion (§7.4).

### 7.3 Local overlay additions

- The local overlay is the researcher's own layer on top of the
  reference base, added to over time: local places the base lacks
  (cemetery, church, farm, school, historical settlement, plot/lot
  subdivisions), historical/variant names pinned onto a reference
  place, jurisdiction-as-of assertions, coordinates, and upstream
  cross-references — each with citations, confidence, asserted-by,
  and licence (§7.6) like any assertion (§5).
- **Upstream never overwrites local.** A base re-import, a full-places
  import, or a sync must not overwrite, rename, re-parent, or delete
  a local place or a local assertion pinned to a reference place.
  An upstream row matching a local place is skipped with a warning
  naming both GUIDs; merging them is a human decision (§4).
- Local corrections to reference data are overlay assertions, not
  edits to the reference row — so the next base update cannot erase
  the correction, and the disagreement stays visible with its
  evidence (the assertion-workbench rule applied to places: current
  working conclusion on top, assertions underneath, losing
  assertions kept).
- Sensitive local places (a living person's home/farm, a private
  burial plot) carry a privacy class (§13) and mask with it in every
  surface and export; coordinates mask with the place.

### 7.4 Historical names and jurisdiction as-of

- A name is an assertion with a period: `validFromYear` /
  `validToYear` (either side may be absent = open-ended, §7),
  language, citations, confidence. Historical, variant, and current
  names coexist; display picks the name valid as-of the event year,
  exchange keeps all. A renamed place is one GUID with name
  assertions over time, not a new place per name — unless the
  settlement itself moved/split, which is a new GUID linked by a
  stated relationship, basis recorded.
- Jurisdiction is likewise an assertion with a period: parent place
  GUID (or upstream ID where the parent has no local GUID yet),
  valid-from/to years, citations, confidence. County formation,
  boundary changes, and state/country changes are successive
  jurisdiction assertions on one place GUID.
- **As-of resolution**: given a place GUID and a year, the chain is
  built from the name and jurisdiction assertions valid in that
  year. Where no assertion covers the year, or two conflicting
  assertions both cover it, the result reports the gap/conflict
  with the competing assertions — it does not fall back silently to
  the modern chain. Negative evidence ("searched county formation
  records, no earlier parent found", §9) may support an as-of claim
  and exchanges with it.
- Parent GUIDs are linked explicitly; an importer must not invent a
  parent GUID from a name string. An unlinked parent stays an
  upstream ID or a name assertion until a human links it.

### 7.5 Sharing format — places JSONL, local sub-level

- Places exchange as JSONL (§2): in a container as `places.jsonl`,
  or standalone as a bare `.jsonl` file. First line is a header:
  `{"type":"frex-header","frex":"0.2.1","profile":"places",
  "scope":"full|local","producer":"…","created":"…",
  "counts":{…},"licenceSummary":[…]}`. One place/tombstone record
  per following line, streamable, UTF-8, GUIDs preserved. A header
  naming `"frex":"0.2"` with `"profile":"places"` (pre-0.2.1
  implementations) is read as this profile; writers emit `0.2.1`.
- **Full places scope** carries reference + local records. Every
  record carries its own source/licence (§7.6); a full export is
  only as shareable as its most restricted record, and the header
  licence summary says so.
- **Local sub-level scope** (`scope:"local"`) carries only the local
  overlay additions (§7.3) — local places, pinned names/jurisdictions/
  cross-references, and local tombstones — plus the upstream IDs
  needed to pin them onto the receiver's reference base. This is the
  default sharing level: a researcher shares their own location work
  without redistributing a third-party gazetteer, and the receiver
  applies it over their own base. A local file applied to a base
  lacking a pinned upstream ID reports those records unresolved,
  held — never dropped, never guessed onto a same-named place.
- Full-file exchange first stands (§17.4): a places file is a
  complete statement of its scope, not a delta. Changelog sync of
  place records (§12) is reserved the same way as for other records.

### 7.6 Licences, per record

Licence travels per record, not per file (§13):

- **GeoNames** records: CC BY — attribution required; the record
  carries source + licence so attribution survives re-export.
- **GNIS** records: public domain, marked as such.
- **Getty TGN / FamilySearch / Wikidata** and similar: exchanged as
  **IDs/cross-references only**, unless that system's licence
  expressly permits redistributing the data itself; the ID is a
  fact, the gazetteer content is theirs.
- **Local overlay** records: the sharer's stated terms in the record
  (`licence` field); absent terms, the record is shared for the
  receiver's research use, not for republication, and a re-export
  must carry the original terms forward, not replace them.
- A record with unknown licence is exchanged as GUID + upstream IDs
  + facts only. Stripping source/licence fields on import or
  re-export is non-conformant; validators flag licence-less
  reference records.

### 7.7 Import preview, conflicts, tombstones

- **Preview first, writes nothing.** Importing a places file (either
  scope) first produces a preview classifying every record:
  `New`, `UpdateReference`, `ConflictLocal`, `Tombstone`,
  `SkipTombstoned`, `Invalid` — with counts and the GUIDs in each
  class. Nothing is written until the researcher confirms.
- `UpdateReference` may update reference-layer rows in place under
  the same GUID (§7.2). It must not touch local records or pinned
  local assertions.
- **`ConflictLocal`** — an incoming record that would overwrite,
  rename, re-parent, or tombstone-delete a local place or pinned
  local assertion — is **held by default**. It applies only with
  approval naming that **exact GUID**, for that import. There is no
  blanket "overwrite all local" approval, and approval of one GUID
  approves no other. Held conflicts stay listed until decided;
  declining one keeps the local record exactly as it was.
- **Tombstones**: `{"type":"place-tombstone","id":"place-guid",
  "reason":"erasure|retraction|duplicate","mergedInto":"guid-or-null",
  "assertedBy":"…","assertedAt":"…"}`. Tombstones propagate through
  sharing/sync and **block resurrection**: a later import carrying
  the tombstoned GUID is `SkipTombstoned`, reported, not revived —
  including when a reference base re-adds the upstream row.
  Un-tombstoning is a human decision recorded as a new assertion,
  never a side effect of import. A tombstone against a *local*
  place from another sharer is `ConflictLocal` (above), not an
  automatic delete; erasure of one's own sensitive local place
  (§7.3) propagates as a tombstone with the place data purged,
  GUID remaining (§13).
- Duplicate places (different GUIDs, same place) merge only by human
  decision (§4 case 3): survivor GUID kept, losing GUID in
  `mergedFrom` and still resolving, name/jurisdiction assertions
  from both survive, references (assertions, FAN links, burials)
  follow the survivor.

## 8. DNA — first-class

- **Kit**: GUID, service, owner person GUID, manager (separate from
  owner — manager is never assumed owner), permission
  (`controlled|notes-only|view-only`), primary flag, consent scope
  (§13). One person, many kits; one manager, many owners. Name alone
  never links kits; linking requires explicit confirmation or
  near-identical cM across the same counterpart kits, basis recorded.
  ~3,400 cM pairs raise a duplicate/identical-twin warning.
- **Match observation**: kit pair, shared cM (weighted/unweighted),
  segments, longest segment, side (paternal/maternal/both/unknown),
  service, date observed. Observations are dated — cM changes are
  history, not overwrites.
- **Segment**: chromosome, start/end with coordinate build named
  (§17), cM, SNPs, source kit. Triangulation groups are records
  referencing segments.
- **Placement**: match → proposed MRCA couple + ordered path (up
  through the MRCA couple and back down, every person named), state
  `proposed|placed|accepted|rejected|possible-only`, evidence list,
  cM-fit verdict against the placed relationship **to the kit owner**
  (not to the researcher). Placed is not accepted until a researcher
  accepts it. Blind building: placements are proposed from kit
  GUID/name, cM/segments, shared matches only — never seeded with the
  known tree, never an invented connector/MRCA name.
- **Status colour** is data: `solid|unplaced|abnormal-cm`
  (black/blue/orange), with reason. Filterable, countable.
- **Reconstructed kit**: every untested person may carry one,
  accumulating segment evidence passing through them — source kit,
  path, confidence, coverage. Always marked reconstructed, never
  presented as tested, in every surface including genogram badges.
- **Done-state**: per match/person, which of markers, citation,
  picture, tags, notes are done, so switching kits never redoes
  finished work. Counts are exchangeable.

## 9. Research state

- Research log entries, negative searches ("searched X, not found,
  date"), brick-wall flags with evidence so far, open questions.
- Hypotheses are assertions with `confidence:"hypothesis"` and
  supporting/contradicting evidence linked. A likely-but-unproven
  father stays likely-but-unproven in the file, not silently promoted
  or dropped.
- Auto-review proposals (new matches, cM changes, missing markers/
  citations) exchange as proposals only; nothing auto-accepts a
  placement or edits an external site.

## 10. Genogram — full professional support, DNA overlay

Supported in full even for researchers who use only part of it.
**Cards and genogram symbols are complementary**: the symbol carries
shape/line meaning, the attached compact card carries detail (name,
dates, kit badge/status). Exchange carries both; renderers offer
combined (first-class default), symbols-only, and cards-only. Selecting
symbol or card selects the same person.

- **Person symbol**: kind (male square / female circle / unknown +
  nonbinary diamond / transgender inner-shape variants / intersex),
  life status (deceased X, stillbirth, miscarriage, induced abortion,
  pregnancy), index-person double outline, placement brackets (adopted
  solid, foster dashed). Symbol kind is an assertion (§5).
- **Union line**: kind (marriage, divorce `//`, separation `/`,
  cohabitation dashed, engaged, committed double, affair dotted),
  start/end years.
- **Emotional line**: kind (close, very close/fused, conflictual
  zigzag, distant dotted, cut-off, hostile, close-hostile, focused-on,
  neglect, abuse arrows, harmonious, indifferent), direction where
  directed, provenance — emotional claims may conflict; both sides
  exchange.
- **Medical condition**: condition name, shading pattern slot (one
  slot = one condition per document; legend exchanged in
  `legend.json`), age at onset, cause-of-death flag. Living-person
  conditions follow the person's privacy class (§13) and mask with
  the person.
- **Household**: label + member GUIDs (dotted outline).
- **Annotation**: cultural/spiritual/occupation/migration text + symbol,
  attached to a person or the document.
- **Birth event** (§6) renders with twin connectors; multiple birth
  always called out.

### DNA matching overlay on the genogram

- **Kit badge** per person: kit GUID, service (colour: Ancestry green,
  MyHeritage teal, GEDmatch orange, FTDNA blue, 23andMe pink), primary
  flag; or reconstructed badge with coverage %, always marked; untested
  plain. Kit GUIDs exchange exact and copyable; living masking hides
  them with the person.
- **Match overlay** between displayed people: kit pair GUIDs, shared
  cM/segments, status colour (black/blue/orange, §8), placed
  relationship to the kit owner, expected cM range + fit verdict,
  half-relationship label, shared-match count, cluster id for tinting.
- **MRCA highlight**: MRCA couple GUIDs + ordered path person GUIDs,
  so a receiving program highlights the same path without recomputing.
- DNA consent scope (§13) governs overlay exchange; the pure genogram
  profile (§3) carries no DNA overlay.

GEDCOM has no home for genogram records: GEDCOM rendering reports them
in the loss report by count and kind, never silently (§15).

## 11. Sources, citations, media

- Source and citation are records with GUIDs; citations attach per
  assertion/tag, not per person.
- Media referenced by content hash; identical files stored once.
  Media regions (crop/face boxes, e.g. Family Historian `_AREA`/`_CROP`)
  are records referencing the media GUID + geometry.
- Rights holder and licence per source/media item (§13).

## 12. Change and sync

- `changelog.jsonl`: append-only record operations (add/update/merge/
  retract) with GUID, timestamp, author. Sync is exchanging changelog
  tails, not re-downloading 136,000 people because 20 changed.
- Retraction is a record, not a deletion. Nothing vanishes silently —
  except erasure of living-person data on request (§13), which leaves
  a tombstone GUID.
- Any number of changes syncs, in batches, resumably, with per-record
  conflict reporting (§4 case 1) instead of whole-file failure. A sync
  breaking point is a defect.

## 13. Legal restraints and consent

Restraints travel with the data, per record, not as a blanket file
licence. Conformance means honouring the flags, not interpreting law;
the file carries machine-readable flags plus a human-readable note,
never legal advice.

- **Consent enables exchange**: restraints are consent records, not
  bans. If two researchers both consent — and the kit owners / living
  people whose data it is have consented to that scope — the exchange
  is allowed even under the strictest governance, because the consent
  (who, what scope, when) is recorded in the container. What is blocked
  is exchange *beyond* recorded consent. Two researchers cannot consent
  away a third person's privacy or a kit owner's scope; that part stays
  masked or withheld until that person consents too.
- **Privacy**: living-person records carry a `privacy` class
  (public / masked / withheld) and, where known, jurisdiction.
  Exporters honour the strictest class present; a masked export must
  not leak withheld values in notes, media filenames, genogram
  conditions, kit GUIDs, or changelog history. Masking is consistent
  on every surface (search, previews, reports, query answers); a name
  masked in one surface and shown in another is a failure. The
  manifest carries the privacy declaration: full, living-masked, or
  public.
- **DNA consent**: each kit carries consent scope (placement work,
  publication, research, no redistribution). A kit shared for placement
  work is not thereby shared for publication. Exchange exceeding a
  kit's scope is non-conformant; validators flag it.
- **Copyright**: per-item rights (§11). Facts-only profile (§3) is
  always producible. Place records carry per-record source/licence
  (§7.6); the local sub-level places scope (§7.5) exists so sharing
  one's own location work never requires redistributing a licensed
  reference base.
- **Terms of service**: data obtained under a service's terms (e.g.
  match lists) is marked with origin + terms reference. The format
  records the restraint; it does not launder it.
- **Erasure/correction**: retractions (§12) propagate through sync; a
  retracted living-person record is purgeable from changelog history
  on request, tombstone GUID remaining.

## 14. Vendor-direct reading — preferred path

Working directly with vendor files is better for data exchange than
GEDCOM round-trips. FREX treats vendor-direct as the preferred ingest
path and GEDCOM as fallback:

- Readers map vendor files into FREX assertions, vendor IDs preserved,
  stable GUIDs derived from them (§4), so re-import keeps identity:
  - **TMG** (The Master Genealogist): project folder (`.pjc` + DBF
    tables, memo `.fpt`/`.dbt`) or zip, protected zip supported.
    People, names, tags/events, witnesses/roles, flags, citations,
    sources, places. Column-alias mapping; unmapped tables/columns
    loss-reported by name.
  - **Family Tree Maker**: `.ftmb` backup (zip container: embedded
    `.ftm`, embedded `.ged`, media) and `.ftm` tree (SQLite in modern
    FTM, opened read-only/immutable on a temp copy). Heuristic
    extraction when Person/Family/Event-shaped tables are recognisable,
    labelled heuristic; opaque schema is reported with a probe summary
    instead of inventing people. Embedded GEDCOM imports normally.
  - **RootsMagic**: `.rmtree`/`.rmgc` SQLite read-only/immutable;
    Person/Name/Family/Child/Event/FactType/Place/Source/Citation/
    Witness tables; proprietary dates kept raw and flagged, never
    reinterpreted; other tables loss entries.
  - **Family Historian**: project folder or its native GEDCOM 7 file
    directly (FH 7 is a native GEDCOM 7 exporter). Extensions harvested,
    not dropped: `_WITN` witnesses with role, custom fact/fact-set tags
    as events, media regions preserved; other underscore tags counted
    in the loss report.
- Every reader emits a **loss report** (unmapped tables/columns/tags
  with counts); the report travels in the container manifest. Loss is
  never silent, in either direction.
- Vendor files are read-only inputs, never written. A FREX container
  never writes back into a vendor format silently; vendor export, if
  built, is a separate explicit rendering with its own loss report.
- Protected vendor containers follow §2: decrypted in memory/temp
  only; passwords never enter the container.
- Import goes through a preview (counts, loss, warnings,
  confirm/cancel) before anything is written.

## 15. GEDCOM rendering and conformance

- GEDCOM 7 rendering (`gedcom.ged` entry or standalone export) is the
  legacy bridge, not the record. GEDCOM 7 already provides UTF-8 only,
  no line limit, no CONC, GEDZIP (`.gdz`), `@VOID@`, ROLE/PHRASE, SCHMA
  extension-tag URIs, CROP, shared notes, EXID/UID — FREX sits above
  that syntax with what GEDCOM 7 still lacks: required preserved
  identity, assertions/confidence/asserted-by, DNA kits/cM/segments/
  placements/reconstructed kits, simultaneous relationship kinds and
  birth-event/zygosity, genogram records, research/done state,
  changelog sync, consent restraints, loss reporting.
- Import from GEDCOM 5.5.1 and 7.0 (incl. GEDZIP and protected zip)
  and export to either carry a **loss report both ways**, naming
  exactly what could not be represented / what the target strips
  (genogram, DNA, assertions, consent by count and kind; places
  render as their standard display chain (§7.1), with place GUIDs,
  upstream IDs, historical names, jurisdiction-as-of periods, and
  the reference/local layer distinction reported as loss). Loss is
  reported, never silent. Proprietary tags (`_APID` etc.) are reported
  as info grouped by tag, never silently treated as standard facts.
  An export count is what that export preserved, not the tree total.

Conformance levels (a claim must name its level):

- **Reader** — opens all five profiles, preserves GUIDs, honours
  privacy/consent flags, reports dangling references and GUID
  conflicts (§4) without auto-merge. A places reader additionally
  previews before writing (§7.7), never lets reference data
  overwrite the local overlay, and honours tombstones.
- **Writer** — Reader plus: emits valid manifest/graph, assertions
  cited (non-possible), consent records for restricted data, loss
  report on any non-FREX rendering.
- **Sync** — Writer plus: changelog exchange, per-record conflicts,
  retraction/erasure propagation with tombstones.
- A validator ships with the standard: structure, GUID uniqueness,
  reference integrity, assertion completeness, date validity, DNA
  observation sanity, profile/record-type match, privacy/consent
  declaration, genogram legend completeness, place-record
  completeness (layer, source/licence present, name/jurisdiction
  periods valid, upstream IDs well-formed, tombstoned GUIDs not
  also present as live records). Grouped counts,
  toggleable rules, examples capped, living masked, no raw record text
  in messages. Versioning is semantic, in the manifest; readers accept
  the previous major version.

## 16. Name, licences, governance

- The name is the stickler point: it must be trademark-clear, not
  confusingly similar to GEDCOM/FamilySearch marks, and usable by
  anyone without permission. **FREX is a placeholder until checked**;
  the extension/media type change with the final name, record formats
  do not.
- Implementable royalty-free: specification text under CC BY, reference
  code under Apache 2.0, no patent claims on required features, no
  certification fee. Conformance is self-declared by level (§15) plus
  the shipped validator.

## 17. Open questions, with recommendations

1. **Name** — FREX placeholder. *Recommendation:* keep FREX through
   draft; trademark search before any public release; do not block
   implementation on it.
2. **JSONL vs SQLite inside the container** — *Recommendation:* JSONL
   canonical (streamable, diffable, changelog-friendly); SQLite allowed
   as an optional derived index entry, never the only copy. Revisit if
   random-access import of very large trees proves too slow.
3. **Segment coordinate builds first** — *Recommendation:* name the
   build on every segment (required field, no default assumption);
   support GRCh37/hg19 and GRCh38/hg38 first (services still report
   both), lift-over recorded as a new observation, never an overwrite.
4. **Changelog sync vs full-file exchange first** — *Decided
   (project author, 30 Dec 2026, original recommendation):* full-file
   exchange first; changelog format reserved in v0.2 (§12) so
   Sync-level conformance (§15) can ship without a format break.
   Places exchange follows the same decision (§7.5).
5. **Reference place base** — *Recommendation (31 Dec 2026):* no
   single mandated base. GeoNames (offline, CC BY) as the usual
   reference layer, GNIS for US official names, Getty TGN /
   FamilySearch / Wikidata as ID cross-references (§7.2, §7.6);
   historical jurisdiction truth lives in the local overlay
   (§7.3–§7.4), because no current gazetteer carries it.

## 18. What FREX deliberately is not

- Not a website, not a sync service, not a DNA matching engine.
- Not a replacement for source images or for citing them.
- Not a claim of truth: it exchanges claims and evidence so researchers
  can judge. Confidence labels travel with the data; the standard does
  not decide who is right.
- Not legal advice (§13) and not a laundering route for service-terms
  or consent restraints.

### Database independence (project author, 30 Dec 2026)

FREX is database-independent. The canonical form is streamable records
(JSONL) in the container; no database engine, schema, or vendor product
is required to read, write, validate, or exchange it. SQLite, Postgres,
graph stores, or flat files are local implementation choices behind the
format, never part of it. A conformant reader on a bare filesystem must
suffice.

### No raw DNA data (project author, 30 Dec 2026)

FREX never carries, offers to carry, or embeds full raw DNA data
(genotype files, VCF, BAM, raw SNP arrays). It carries match
observations, cM/segments, placements, kit metadata and consent scope
only. Raw data stays with the kit owner and testing service; a FREX
file referencing a kit by GUID and service is the boundary. Validators
reject containers containing raw genotype payloads.
