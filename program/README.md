# DNA Tree (C#) — extracted from Copilot archive

## Headline feature: genogram birth-event tree
No other genealogy program shows a genogram tree with the birth event
itself — single vs multiple, and zygosity. Here the birth event is a
first-class node grouping siblings; identical sets draw with the
genogram bar, fraternal as a plain V (person cards by default;
shapes optional toggle; multiple birth always badged, zygosity
unknown first-class), with DNA implications built in
(identical ~100%, duplicate-kit warning, reconstructed-kit transfer).
See docs/genogram-birth-events.md.

Extracted 2026-12-28 from
`~/workspace/imports/copilot-conversations/Conversations/Build DNA Tree Clone in C#.md`
(see MANIFEST.md for per-file source turns). Latest/corrected
version of each file preferred.

## Structure
- `src/Genealogy.Domain` — Person/Family/Relationship/Event/
  SourceCitation/MediaObject + `Tmg/` modernized-TMG model (new)
- `src/Genealogy.Gedcom` — GEDCOM 5.5.1 parser (Models, Parsing,
  Validation, Dates, Mappers), GedZipReader fragment
- `src/Genealogy.Dna` — DnaProfile/DnaMatch +
  `Reconstruction/` reconstructed-kit model +
  `TreeBuilder/` blind DNA-to-tree engine (docs/dna-tree-builder.md):
  observations/CSV import, cM relationship candidates, shared-match
  clustering, MRCA/connector placement proposals with evidence/confidence,
  approve/reject review (placed != accepted), reconstructed credit on approval
- `src/Genealogy.Graph` — Nov 2026 canonical graph model
  (NodeId/EdgeId, PersonNode, EventNode/BirthEventNode,
  multiple-birth groups, ParticipationEdge)
- `src/Genealogy.Console` — parse a GEDCOM file, print counts;
  `validate <file.ged>` grouped streaming validator and
  `fix <in.ged> <out.ged>` GEDCOM editor (safe fixes, dry-run
  counts, original never overwritten; docs/gedcom-validator.md)
- Multi-kit + kit management + manager!=owner (docs/multi-kit-kit-management.md):
  person with kits across services, primary kit, link only by explicit
  confirmation or near-identical cM across same counterpart combination,
  duplicate/identical-twin warning; kit registry controlled/match-only,
  status, import/review dates, auto-review proposal queue approve/hold,
  audit; manager supports many persons/kits at Controlled/NotesOnly/ViewOnly
- Worked-data importers (docs/worked-data-importers.md): Ancestry match CSV,
  ThruLines CSV, GEDCOM DNA Markers/notes/picture, match-note parsing,
  tags black/blue/orange, Python SQLite + inbox CSVs; provenance + raw unknowns
- Real tree (docs/real-tree-import.md): full Ancestry GEDCOM streaming +
  progress, small FTM subset overlay merge by IDs/GUIDs not name,
  living masking, paged search; real tree NOT loaded until file supplied
- Import dialogs (kit + GEDCOM): preview/confirm/cancel modals;
  kit service/owner/manager/permission/primary/duplicate-GUID policy,
  GEDCOM full vs FTM subset-overlay, source, living masking, DNA
  Markers linking on/off + report, streaming progress
  (docs/multi-kit-kit-management.md, docs/real-tree-import.md)
- Blank DNA base first (docs/dna-base-first.md): blank project → import
  DNA kits/matches → import GEDCOM → reconcile; DNA Markers GUID facts
  auto-link exact GUID, duplicate/unmatched reported, never name-only;
  placement proposals reconcile, placed != accepted
- `src/Genealogy.Api` — web UI visuals (wwwroot static HTML/CSS/JS, no npm):
  TMG person view, tree cards/icons, clusters, placement review,
  Cypher + AI stub, dark mode, search; synthetic demo data (docs/web-ui.md)
- `src/Genealogy.Graph/Cypher` — read-only Cypher subset + AI generator layer (docs/cypher-ai.md)
- Relationship kinds + tree icons (docs/family-historian-icons.md):
  `ParentOf.Kind` Biological/Adoptive/Foster/Step/LegalGuardian/Unknown,
  icon/badge + line-style catalog, legend, All/Biological/Legal view
  filters; DNA traversal biological-only, legal view legal kinds;
  Cypher `PARENT_OF {kind, isBiological, isLegal}`
- `tests/Genealogy.Gedcom.Tests`, `tests/Genealogy.Graph.Tests` — xUnit + FluentAssertions tests
- `samples/sample551.ged` — synthetic sample
- `docs/` — TMG-modernized design, reconstructed kits

Target: net11.0 / C# 15 (Directory.Build.props, LangVersion preview for unions;
global.json SDK 11.0.100 rollForward latestFeature, allowPrerelease),
central package versions.
Graph edges: `public union Edge(ParentOf, Spouse, Witness,
SegmentPassesThrough, MatchTo)` in src/Genealogy.Graph/Edge.cs,
exhaustive switch in EdgeDescribe, default(Edge).Value null handled first.
ParticipationEdge kept as stored form.


- Assertion workbench + FAN + cemetery + forensic mode (2026-12-31,
  docs/assertion-workbench-fan-cemetery.md): one birth/death
  conclusion card, assertions/conflicts/negative evidence/DNA
  alignment (low-cM weak capped, non-alignment negative) underneath,
  transparent scored reasons, online-tree common acceptance weighted
  0.25. FAN Friends/Associates/Neighbors cluster; cemetery section/
  lot/plot/monument/sexton adjacency feeding FAN. Forensic guide is
  a setting with team roles (lead signs), checklist, cited markdown
  report, no credential claimed. Elias Hartwell fixture Ashford vs
  Mercer, Cedar FAN, Mercer DNA negative; cemetery demo synthetic.
  Api /api/workbench + /report, Workbench tab.
- Location database + FREX place sharing (2026-12-31,
  docs/location-database.md): GeoNames/GNIS reference importers
  (user files, no scraping), Getty/FamilySearch id crossrefs,
  local overlay never overwritten upstream, historical names +
  jurisdiction as-of year, city/county/state/country format,
  place GUIDs in workbench/FAN/cemetery. FREX places JSONL
  local-only or full, source/license, tombstones, conflict
  preview, local overwrite only per-GUID approval.
  Api /api/places, /standardize, /frex. Event location edit
  propagation: preview all matching events + near variants,
  per-item/all-exact/none, investigation warnings (same-name
  cities, city/county distance, jurisdiction as-of date, coords,
  address mismatch); CLI investigate/event-edit.
- Synthetic 300-person location dataset (2026-12-31, test fixture
  `SyntheticLocationDataset`): deterministic, labelled synthetic,
  300 persons / 376 places / 900 event place uses. Same-name cities
  in six states, far city/county filings, historical names +
  jurisdictions, cemetery section/lot/plot and church containers,
  private living addresses, offline geocode rows, propagation
  exact/near-variant candidates. 14 tests: search, standardize
  (single + batch), investigate, propagation, dedupe, container
  open/tree, private masking, geocode approval at that scale.
- Ancestry multi-kit import (2026-12-31): point at one CSV/TSV
  match-list file per kit, many kits at once; preview (counts,
  warnings, errors) then confirm/cancel — preview mutates nothing.
  Kits keyed by GUID, never merged by name; owner, manager and
  permission (controlled/notes/view) are separate facts per kit.
  Shared cM, segments, longest segment, side and shared-match
  GUIDs read when columns are present. Re-import dedupes by kit
  pair (new/updated/unchanged; an older file never overwrites a
  newer observation). Feeds the blind DNA tree builder (proposals
  only). Persisted in FrexStore (schema v4) + FREX JSONL.
  Api /api/ancestry/kits, /import/preview, /import/{id}/confirm,
  /import/{id}/cancel, /blind-build/{homeKitId}.
- Manual person entry + kit access (2026-12-31): person first —
  create the first person by hand (name, dates, places; typed
  wording kept verbatim, standardised place GUID linked), attach
  their kit data (owner link, primary kit), and record which
  other kits they can access/manage at controlled, notes-only or
  view-only level. Access is separate from ownership and never
  moves it. DNA kit import offers the accessible kits and prompts
  per kit at preview (Import / Skip / Later for each; confirm
  refuses without a decision for every prompted kit); a batch
  file for a kit with no access record is blocked — others' kits
  are never auto-imported. Persisted (manual_people, kit_access)
  + FREX JSONL. Api /api/people/manual (+ /kits, /kit-access),
  /api/ancestry/import/offers/{personId}. No dedicated web form
  yet — Api/core only.

## Tests and code coverage

279 tests (xUnit + FluentAssertions) in `tests/Genealogy.Gedcom.Tests`
and `tests/Genealogy.Graph.Tests`. Coverlet (`coverlet.collector`,
central version in Directory.Packages.props) is referenced by both
test projects.

Plain test run, from `program/`:

```
dotnet test Genealogy.sln
```

With coverage (Cobertura XML per test project under `TestResults/`):

```
dotnet test Genealogy.sln --settings coverage.runsettings --collect:"XPlat Code Coverage"
```

Or use the script, which cleans `TestResults/` first and builds an
HTML report if ReportGenerator is installed:

```
.\coverage.bat        # Windows (recommended)
./coverage.sh         # Linux/macOS
```

On Windows use `coverage.bat`: `coverage.ps1` is unsigned, so a
plain `.\coverage.ps1` is blocked by the default execution policy
("not digitally signed"). The batch file runs it with
`powershell -ExecutionPolicy Bypass -File .\coverage.ps1`, which
applies to that run only and changes no machine setting. Running
that PowerShell command directly works too.

Optional HTML report tool, one-time install:

```
dotnet tool install -g dotnet-reportgenerator-globaltool
```

Then re-run the script; report lands in `coverage-report/index.html`
with a text summary printed. `coverage.runsettings` excludes test
assemblies and generated code. Note: coverage only counts assemblies
the tests load — Gedcom and Graph (and what they pull in); Api/Console
UI code is not exercised by the test projects, so it does not appear.
`TestResults/` and `coverage-report/` are gitignored.

## Build status (verified 2026-12-29)
- GEDCOM validator + editor (2026-12-29): streaming validator
  (structure/tags/pointers/dates/duplicates/header, toggleable,
  capped examples, living masked) + fix engine (CONC split, level
  jumps, TRLR, identical-duplicate removal, DATE normalization,
  invalid chars, opt-in tag strip, reciprocity back-links) in
  console + Api `/api/gedcom/validate|fix` + Validate & fix tab.
  Build succeeded 0 warnings/0 errors (temp SDK 11.0.100-rc.3);
  27 new tests compile, expected total 144; test EXECUTION still
  hangs in VM testhost (240s timeout) — Windows run owed.
  Real Ancestry GEDCOM validated aggregate-only in ~20s.
- GEDCOM 7 + GEDZIP (2026-12-29): validator run on official
  maximal70/minimal70/tree1/tree2/extensions (.ged and .gdz) —
  our bugs fixed (@VOID@, full 7.0 tag set, extension-calendar
  dates, open FROM/TO, custom-record context, SOUR optional in
  7.0, no CONC split in 7.0); official files now 0 errors /
  0 warnings. .gdz + zip-wrapped .ged reading in validate/fix/
  import/API/UI; fix to .gdz preserves media byte-for-byte.
  12 new synthetic tests compile, expected total 156; build
  0 warnings/0 errors (SDK 11.0.101); test execution still hangs
  in VM — Windows run owed.
- Full professional genogram + DNA matching (2026-12-30,
  docs/genogram-full.md): McGoldrick symbols/lines (gender variants,
  deceased/stillbirth/miscarriage/abortion/pregnancy, adoption/foster
  brackets, union + emotional lines, medical pattern shading with
  legend, households, cultural/spiritual annotations), three-generation
  SVG layout/render, dark+light, living masked. Cards and symbols are
  complementary — Combined card+symbol mode first-class/default, pure
  symbol/card modes kept, click selects same person. DNA overlay: kit
  badges by service colour, reconstructed badge + coverage, match lines
  cM/segments black/blue/orange, expected-vs-actual fit verdict, half
  labelled, MRCA couple + path highlight with every person named,
  shared-match counts, cluster tinting. Api `/api/genogram` +
  `/api/genogram.svg`, Genogram + DNA tab, SVG/PNG download. FREX spec
  §14 genogram + DNA overlay records; GEDCOM loss reported.
  10 new tests compile, expected total 166; build 0 warnings/0 errors
  (SDK 11.0.101); Api smoke verified; test execution hangs in VM —
  Windows run owed.
- Protected zip + FTM + direct vendor readers (2026-12-30,
  docs/protected-zip-ftm.md, docs/vendor-readers.md): ZipCrypto +
  WinZip AES reading (SharpZipLib) in validate/fix/imports/tree
  loader; password via env/prompt/UI field only when encrypted
  detected, never stored/logged, plain --password refused, wrong
  password = clear error nothing imported, fix output plain.
  .ftmb inventory + .ftm SQLite read-only/immutable probe (tables/
  heuristic counts, no names read, never claimed as full import).
  Vendor-direct preferred, GEDCOM fallback: TMG .pjc+DBF reader
  (own DBF/memo parser, alias mapping, witnesses/flags/citations),
  RootsMagic .rmtree SQLite, Family Historian project/native
  GEDCOM 7 (_WITN witnesses, fact sets, media regions), FTM
  heuristic extraction. Common model, stable GUIDs from vendor
  IDs, loss report never silent, living masked, import preview
  dialog + console vendor-import + Api /api/vendor/import/* and
  /api/ftm/probe. FREX spec §15 vendor-direct. 21 new tests
  compile, expected total 187; build 0 warnings/0 errors;
  console + Api smoke verified on synthetic fixtures; test
  execution hangs in VM — Windows run owed.

- GEDmatch segment importer (2026-12-30): export files only, no
  scraping/unofficial API, never raw genotype data (refused). One-to-many,
  one-to-one segments, triangulation, segment search; tolerant header
  aliases, preview/confirm/cancel, dedupe on re-export. Dated segment
  observations, GRCh37 build named, kit GUIDs stable from kit numbers,
  source SHA-256, consent scope. Triangulation groups computed (3+ kits
  overlapping), chromosome browser tab (per-chromosome SVG, group
  colours, kit-pair filter), genogram overlay fed from segments,
  reconstructed credit on approved placements only. FREX JSONL
  observations-only export + validator rejecting raw payloads.
  12 new tests compile, expected total 199; build 0 warnings/0 errors;
  console + Api smoke verified synthetic; test execution hangs in VM —
  Windows run owed. Docs: docs/gedmatch-importer.md.

## Build status (verified 2026-12-28)
- Multi-kit/kit-management/manager + worked-data importers + real-tree
  streaming/overlay (2026-12-28): build succeeded 0 warnings/0 errors,
  temp SDK 11.0.101; Api smoke: /api/kits, review-queue hold, MANAGES
  Cypher, /api/tree sample + subset-overlay import. 22 new tests compile;
  Windows dotnet test is execution verification (VM testhost hangs).
- .NET 11 retarget: temp SDK 11.0.101 installed for verification.
- `dotnet build Genealogy.sln` — SUCCEEDED net11.0, 0 warnings,
  0 errors, union Edge included. (Earlier net9.0 build also passed.)
- Console smoke on synthetic sample: Issues 0, Individuals 2,
  Families 1.
- Relationship kinds/icons + genogram birth events (2026-12-28): build
  succeeded 0 warnings/0 errors, temp SDK 11.0.101; graph tests compile,
  test execution still hangs in VM (90s timeout, no results).
- Cypher/AI (2026-12-28): build succeeded 0 warnings/0 errors with temp
  SDK 11.0.101; console smoke verified ancestors *1..3, DELETE rejection,
  AI stub generate->validate->execute. Graph tests compile.
- DNA-to-tree builder (2026-12-28): build succeeded 0 warnings/0 errors
  temp SDK 11.0.101; console `dna-demo` verified 3 clusters/6 placements,
  PossibleOnly distant singleton, approval credits reconstructed kits,
  Cypher proposal query. 10 new tests compile.
- `dotnet test` — tests compile; test EXECUTION unverified:
  vstest/testhost hung in this VM (90s connection timeout, then
  280s timeout, no results). Run on Windows to verify.

## Editorial fixes (not in chat, all noted in MANIFEST)
1. Directory.Packages.props: added ManagePackageVersionsCentrally
   (chat omitted it; restore picked ancient package versions).
2. Directory.Build.props: NoWarn CS1591 (extracted code has no
   XML docs; TreatWarningsAsErrors + GenerateDocumentationFile).
3. IContainerReader.cs: NEW scaffold — GedZipReader implemented
   it, interface never defined in chat.
4. Api/Program.cs: NEW minimal scaffold — chat had csproj only.
5. Console/Program.cs: using Genealogy.Gedcom.Parsing (chat used
   Genealogy.Gedcom), path from args.
6. Graph/Api projects added to .sln (chat sln predated them).
7. Graph Ids.cs/Sex.cs restored after extraction overwrite;
   namespace/using added where Nov fragments omitted them.
8. GedZipReader/ImportedMedia: namespace/usings added.

## Gaps / not implemented
- GEDCOM 7 parser: designed in chat, not extracted as code
  (only GedZipReader fragment). No GEDCOM writer/export.
- DNA-to-tree builder: blind proposal engine implemented (above);
  segment triangulation, materialize-on-approve, UI review designed only. Graph genogram projection, FAN, compact memory model:
  Nov design fragments, not extracted as compilable code.
- TMG person view + tree icons: web UI visuals implemented on synthetic
  demo data (docs/web-ui.md); SQLite persistence with FREX JSONL canonical export/import
  (docs/persistence.md);
  GEDCOM PEDI import/export mapping not built (links import as Unknown).
- Reconstructed kits: model + credit on approved placement path;
  automatic segment assignment up a real tree not built (docs/).
- Cypher: subset only (no ORDER BY/aggregation/OPTIONAL MATCH);
  AI provider interface + stub, no live LLM wired; no SQLite loader yet.
- AnselDecoder mentioned in chat, never defined.

## Next steps
1. Windows .NET 11 SDK (project author has it): `dotnet build`, `dotnet test`
   — test execution is the unverified piece (VM testhost hangs).
2. Web UI chosen (2026-12-28); next: real match CSV / GEDCOM loader into UI.
3. GEDCOM 7 + writer; segment assignment for reconstructed kits.

## Web UI (visuals first, 2026-12-28)
Run from solution root:
`dotnet run --project src/Genealogy.Api`
Then open http://localhost:5000 (or the URL it prints).
Tabs: Person (TMG) / Tree / Clusters / Placement review / Cypher + AI.
Synthetic demo data only; approve/reject and Cypher run against the real
engine. AI is an offline stub — no live LLM wired. See docs/web-ui.md.
