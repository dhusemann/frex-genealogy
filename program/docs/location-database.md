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

In-memory only (no persistence yet); GeoNames admin codes need the
code files for names; no map UI; jurisdiction parent GUIDs carried
but not auto-linked; FREX place profile is this implementation's
draft above FREX v0.2, not yet folded into the spec document.
