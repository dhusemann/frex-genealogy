# Full professional genogram + DNA matching

project author (2026-12-30): he would never use the full professional aspects
himself, but wants them supported — and DNA matching as a genogram
feature. Cards and genogram symbols are **complementary**, not either/or.

## Complementary card + symbol (design correction)

- **Combined mode (first-class, default in the Genogram tab):** the
  genogram symbol carries shape/line meaning (sex/gender shape, deceased
  X, index double outline, union/emotional lines); a compact card attached
  under it carries detail (name, dates, kit badge/status, index flag).
- **SymbolsOnly** and **CardsOnly** remain available.
- Clicking a symbol or its card selects the same person; the detail panel
  syncs (name, dates, kits with copyable GUIDs, conditions).

## Model (`src/Genealogy.Graph/Genogram/`)

- `GenogramModel.cs` — people (male square / female circle / unknown &
  nonbinary diamond, transgender inner-shape variants, intersex),
  life status (deceased X, stillbirth, miscarriage, induced abortion,
  pregnancy triangle), placement brackets (adopted solid, foster dashed),
  unions (marriage, divorce `//`, separation `/`, cohabitation dashed,
  engaged, committed double, affair dotted), emotional lines (close,
  very close/fused, conflictual zigzag, distant, cut-off, hostile,
  close-hostile, focused-on, neglect, abuse arrows, harmonious,
  indifferent), medical conditions (pattern/shading slot, age at onset,
  cause of death; one slot = one condition, legend-enforced), households
  (dotted outline), cultural/spiritual/occupation/migration annotations.
  Every record: GUID + provenance (asserted by/at, confidence, note,
  citations) — genogram claims are assertions, not settled facts.
- Birth events tie to the existing birth-event model: multiple birth
  always called out, identical bar / fraternal V / unknown dashed + `?`.
  Zygosity unknown is first-class, never guessed.
- `GenogramDna.cs` — DNA matching layer (below).
- `GenogramLayout.cs` — three-generation layout from a focus person
  (parents above, partners side by side, siblings, children below),
  deterministic, generations up/down configurable.
- `GenogramSvg.cs` — server-side SVG renderer: all layers toggleable,
  legend (symbols, emotional, DNA, medical patterns), dark default +
  light, living masked by default (name, years, conditions, kit GUIDs).
- `SyntheticGenogram.cs` — fictional demo family exercising the above.

## DNA matching layer

- Per person: tested-kit badge (service-colour helix dot: Ancestry green,
  MyHeritage teal, GEDmatch orange, FTDNA blue, 23andMe pink; kit GUID in
  tooltip/panel, copyable), reconstructed-kit badge (`◐` + coverage %,
  always marked reconstructed, never tested), untested plain.
- Match overlay: select a person/kit and matches among displayed people
  draw as labelled lines (`cM/segments`, half labelled, placed
  relationship), coloured black solid/placed, blue unplaced, orange
  abnormal-cM. Expected vs actual cM for the placed relationship to the
  kit owner with fit verdict (fits / below / above expected range).
- MRCA highlight: selecting a match highlights the path up through the
  MRCA couple and back down; side panel names every person on the path
  and the MRCA couple.
- Shared-match count and cluster tinting toggle (deterministic tint per
  cluster id).
- Data shapes mirror the multi-kit/match models (kit GUID, service,
  owner, reconstructed separate); demo kits/matches are fictional only.

## UI / API

- Web UI **Genogram + DNA** tab: focus picker, mode
  (Combined/SymbolsOnly/CardsOnly), toggles emotional/medical/households/
  DNA/clusters/mask-living, selected-person panel, match list, MRCA path
  panel, SVG download, PNG download (browser canvas conversion of SVG).
- `GET /api/genogram?focus=&mode=&emotional=&medical=&households=&dna=&clusters=&maskLiving=&theme=&match=&person=`
  — people/layout/kits/matches/MRCA path + inline SVG.
- `GET /api/genogram.svg?...` — SVG file download.

## Exchange / GEDCOM loss

Genogram records (symbols, emotional lines, conditions, households,
annotations, DNA overlay) are part of the FREX draft spec
(`research-exchange-standard.md`, genogram subsection) so they survive
exchange. GEDCOM has no home for most of this: export must report the
loss (count of genogram records not represented), never drop silently.

## Gaps

- Demo document is synthetic; wiring a real tree + real kits/matches into
  a genogram document is next (same record shapes).
- No genogram editor UI yet (records are model/API level).
- PNG export is client-side canvas conversion; server PNG not built.
