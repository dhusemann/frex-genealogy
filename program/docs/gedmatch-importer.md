# GEDmatch segment importer (2026-12-30)

Legitimate export route only: files project author exports from GEDmatch for
kits he controls. **No scraping, no unofficial API, never raw genotype
data.** The model carries match/segment observations only; raw data
stays with the kit owner and testing service.

## Importers (`Genealogy.Dna/Gedmatch/`)
Tolerant CSV/TSV, headers matched by alias (never position), kind
auto-detected or forced:
- **One-to-many** — kit, name, total cM, largest cM, segments, generations.
- **One-to-one segments** — chr, start, end, cM, SNPs + kit column and
  home kit number (rows without both kit numbers are skipped with a
  warning, never guessed).
- **Triangulation** — segment rows with a group column; imported group
  ids kept as recorded.
- **Segment search** — Kit1/Kit2 segment rows.
Raw genotype files (rsid/allele/genotype columns, VCF/BAM) are refused
with a clear error. Preview shows counts/warnings/rows skipped/file
SHA-256; confirm imports once, cancel discards. Re-exports dedupe by
kit pair + chromosome + start + end + build.

## Model
`SegmentObservation`: dated, kit GUIDs (stable SHA-256-derived from the
GEDmatch kit number — same number, same GUID; name never merges kits),
chromosome/start/end bp, cM, SNPs, **build named on every segment**
(GRCh37 default for GEDmatch; lift-over is a new observation), source
kind/file name/SHA-256, consent scope per observation.
`GedmatchMatchRow`: one-to-many totals. Consent flags: PlacementWork,
SegmentExchange, Publication, Research, NoRedistribution.

## Triangulation + chromosome browser
Groups computed where 3+ distinct kits overlap one region (same build);
imported groups kept. UI tab **GEDmatch + chromosome browser**: import
card (preview/confirm/cancel), kit-pair filter, per-chromosome SVG bars
scaled to GRCh37 lengths, triangulation groups coloured, hover shows
coordinates/cM/SNPs/kits/group. Synthetic demo segments until real
exports are imported.

## Genogram overlay + reconstructed credit
`GedmatchGenogramOverlay` aggregates segments per displayed person pair
(cM, segment count, cluster = triangulation group), GEDmatch-orange kit
badges; unmapped kit numbers reported, never name-guessed.
`GedmatchReconstructionCredit` credits segments to connector persons
**only on approved placements** (placed ≠ accepted), marked
reconstructed, no double-count.

## FREX
`FrexSegmentExchange` exports JSONL segment/match observations
(profile `dna-observations`) only where consent includes
SegmentExchange and not NoRedistribution — withheld records are omitted,
not leaked. Validator rejects raw payload keys/content and segment
records without a named build. FREX never carries full raw DNA data.

## Console / API
```
dotnet run --project src/Genealogy.Console -- gedmatch-import <export.csv|.tsv> [--kit AB1234567] [--kind OneToMany|OneToOneSegments|Triangulation|SegmentSearch] [--frex out.jsonl]
GET  /api/gedmatch?kitA=&kitB=
POST /api/gedmatch/import/preview|{id}/confirm|{id}/cancel
GET  /api/gedmatch/frex
```

## Gaps
Segment/match observations persist via the FREX store
  (docs/persistence.md); Api confirm path not yet wired to it; one-to-one exports without a
kit column need the match kit added as a column or segment-search shape;
GRCh38 lift-over not built; person↔kit mapping for the overlay is
explicit input, not yet wired to the real tree in the UI.
