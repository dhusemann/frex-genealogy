# Location database layer

Reference base + local additions overlay (project author, 2026-12-31).
No single standard handles historical genealogy alone, so:

- **Reference base (read-only, user-supplied files, no scraping):**
  GeoNames TSV download (CC BY 4.0, admin1/admin2 code files resolve
  state/county names), GNIS pipe-delimited download (USGS, public
  domain). Getty TGN / FamilySearch / Wikidata enter as **id
  crossrefs only** via a CSV the user built through those services'
  own interfaces — nothing is fetched or scraped.
- **Local overlay (never overwritten upstream):** local places
  (cemetery, church, farm, school, historical town), historical
  names with year periods, jurisdiction periods (county/state/
  country as of a year — county formed, territory → state), and
  crossrefs pinned onto reference places. Re-importing GeoNames
  updates reference rows in place (same GUID, links survive) and
  leaves every local row/annotation untouched; an upstream row
  matching a local place is skipped with a warning.
- **Format:** `city, county, state, country` — county without the
  word "County" (project author format). `Standardize("Quincy, Adams
  County, IL")` → `Quincy, Adams, Illinois, USA`. Search covers
  current + historical names; `Format(year)` / `NameAsOf(year)`
  give the name and jurisdiction valid that year.
- **GUIDs everywhere:** workbench assertions (`Assertion.PlaceGuid`),
  FAN links (`FanLink.PlaceGuid`, cluster filter by GUID) and
  cemetery burials (`Burial.CemeteryPlaceGuid`; adjacency matches
  by GUID even after a cemetery rename) reference the place GUID,
  typed strings are display fallback only.

## FREX place sharing (JSONL)

`FrexPlaces.ExportJsonl(db, LocalOnly | Full)` — header
`frex 0.2, profile places`, then one `place` record per line:
GUID, name, kind, layer, coordinates, alternate/historical names,
jurisdiction periods, upstream ids, source, license (GeoNames
CC BY 4.0, GNIS public domain, local = sharer's terms, Getty/
FamilySearch ids only). Deleted places export as `tombstone`
records; erasure propagates and a tombstoned GUID is never
resurrected by a later import.

Import is **preview-first**: `PreviewImport` classifies each record
New / UpdateReference / ConflictLocal / Tombstone / SkipTombstoned /
Invalid and writes nothing. `ApplyImport` applies new/reference/
tombstone rows, but **ConflictLocal rows — anything that would
overwrite or delete a local place — are held** unless that exact
GUID is in the approved set. No blanket overwrite approval exists.

API: `GET /api/places?q=&year=`, `GET /api/places/standardize?q=`,
`GET /api/places/frex?localOnly=true` (demo seed, synthetic ids).

## Gaps

Reference base + local overlay persist via the FREX store
  (docs/persistence.md); GeoNames admin codes need the
code files for names; no map UI; jurisdiction parent GUIDs carried
but not auto-linked; FREX place profile is this implementation's
draft above FREX v0.2, not yet folded into the spec document.

## Location standard, containers, bulk, geocoding (2026-12-31)

- **One standard:** one place record/GUID; display chain
  `city, county (no "County"), state, country`, full if known,
  partial allowed, never invented. `OriginalWording` preserved
  verbatim beside the standard chain.
- **Address separate:** `PlaceAddress` structured field, never in
  the place name/chain. Private by default for living people:
  masked in display and FREX export (coordinates too) unless
  explicitly released (`includePrivateAddresses`).
- **Containers:** `ParentPlaceGuid` physical containment —
  cemetery > section > lot > plot, church/hospital/farm >
  building/ward/room/field. Distinct from jurisdiction.
  `Children/ContainerPath/Descendants/Open/FormatFull/
  ValidateContainers`; media refs (survey/map/photo/document) on
  the container; person-card `PersonPlaceLink` GUID opens the
  container view; `Burial.PlotPlaceGuid` + `InContainer`.
- **Separate program:** `src/Genealogy.Places` (`frex-places` CLI),
  same SQLite FREX store (`--db` / `GENEALOGY_DB`) and places
  JSONL as the main program. Commands: list/search/show/open/add/
  standardize/validate/export/import/import-geonames/import-gnis
  plus bulk below. API: `/api/places/page`, `/{guid}/open`,
  `/tree`, `/dedupe`, `/batch-standardize`; Places (bulk) tab is
  paged/virtualized with keyboard (↑/↓/Enter/PgUp/PgDn, / search).
- **Fast bulk (not FTM one-at-a-time):** `PlaceBulk` — paged
  search, dedupe candidates + merge preview/apply (human approval,
  loser tombstoned duplicate, children reparented), batch
  standardize, flattened container tree. CLI: `page`, `dedupe`,
  `merge <survivor> <loser> [--yes]`, `batch-standardize [file]`,
  `tree [guid]`.
- **Geocoding:** `CoordinateAssertion` (lat/lon, precision,
  source, date, by, confidence, provider/id). Offline/
  user-supplied providers first (GeoNames TSV, GNIS, local
  reference base); no network, private address never a query.
  Bulk preview → approve per GUID → apply; overwrite needs its own
  per-GUID approval, never silent. CLI: `geocode-preview [file]`,
  `geocode-apply [file] --approve guid,... [--approve-overwrite
  guid,...] [--include-existing]`.
- **GEDCOM writeback:** `GedcomPlaceEditor` — distinct PLAC list,
  edit once by GUID, preview diff, PLAC/ADDR/MAP-LATI-LONG written
  to every occurrence in a NEW file, original timestamp-backup,
  loss report (container flattening, original wording, media,
  assertions, upstream ids, private address withheld).
  CLI: `gedcom-places <file>`, `gedcom-edit <in> <out> [--map
  "old=new"] [--yes]`.
- **Both programs, one store:** main Api places endpoints load
  fresh from `FrexStore` per request; `PUT /api/places/{guid}`,
  `POST /api/places`, `POST /api/people/{id}/events/{role}/place`,
  `GET /api/people/{id}/places`. `frex-places` bulk CLI shares the
  same DB; `placesRevision` check refuses stale writers in either
  program — reload, no silent divergence/merge.
- **Event edit propagation + investigation guidance**
  (`PlacePropagation`, FREX §9.15): edit a location at one event,
  preview lists every matching use — same GUID / identical typed
  string / same standardised resolution (exact, default selected)
  plus same-name near variants (never default, never in "all") —
  with before/after as of each event year. Apply per-item, all
  exact, or none; declined exact uses on a shared-record field
  edit pin to a legacy copy keeping old values; original wording
  untouched. Warnings per use: same-name cities in state,
  city/county far apart (80/160 km — opposite side of state),
  county/state mismatch, jurisdiction/name not at event date,
  coordinates far (25/100 km), address/place + period mismatch
  (no private address text in messages), container jurisdiction
  mismatch — severity + what to investigate. API:
  `POST /api/places/event-edit/preview|apply`,
  `GET /api/places/{guid}/investigate`. CLI: `investigate <guid>
  [--year --typed --lat --lon]`, `event-edit <uses.json>
  <sourceUseId> <newGuid> [--apply all|none|id,...] [--out file]`.
