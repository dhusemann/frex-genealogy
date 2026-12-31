# Real tree loading (2026-12-28)

the project author's real tree is NOT loaded until he supplies a GEDCOM file.
Synthetic sample: samples/worked-data/worked-tree-synthetic.ged.

## Both routes supported
- Full Ancestry GEDCOM (only option on Ancestry): streaming import,
  records converted one at a time, progress by records/people/percent.
- Small FTM subsets: subset-overlay mode overlays the full tree.
  Merge/dedupe by stable IDs/GUIDs (_UID/UID/GUID/_APID/DNA Markers),
  never name alone. Xrefs match only if same source is asserted.
  Conflicts keep base values and are reported. Unmatched subset
  people are added under prefixed xrefs.

## Export instructions
Ancestry: Trees > your tree > Tree Settings > Export tree >
Download GEDCOM (full tree only). FTM: File > Export > GEDCOM,
choose selected individuals/family subset for a small set; include
notes/media references if offered. Then in web UI Tree tab choose
mode (Full / Small subset overlay), mask-living on/off, upload.
API: GET /api/tree, POST /api/tree/sample, POST /api/tree/import
(multipart file, maskLiving, mode=full|subset-overlay).

## Privacy / living
Living = no death event and born >= 1925 or birth unknown. Masking
replaces name with "Living" and withholds dates/places/events/notes.
Default in UI upload: mask on. Unmask only for private local use.

## Large-tree performance notes
Streaming parser discards raw lines/non-person records; people and
families are retained in memory. Person list is paged/searchable
(max 500/page); Cypher graph projection caps at 5,000 people by
default. A 100k-person GEDCOM will load but graph/UI views must stay
paged/filtered — do not render the whole tree at once. Persistence
(SQLite) is the next step for very large trees; not yet built.
GEDCOM relationship kind stays Unknown (GEDCOM alone does not prove
biological vs legal) until pedigree/adoption data says otherwise.

## GEDCOM import dialog
Tree tab → "Import GEDCOM…" modal, same preview/confirm/cancel pattern
as kit import. Choices: Full (replace; Ancestry full-only export,
streaming parse with progress records/people/bytes/fraction) vs
SubsetOverlay (small FTM set merged onto current tree by stable
IDs/GUIDs, never name; overlay matched/added/conflicts previewed),
source Ancestry/FamilyTreeMaker/Other, living masking on/off,
DNA Markers GUID linking on/off, same-source xrefs for overlay.
Preview reports persons/families/living/DNA Markers unique+duplicate/
markers matching known kits/duplicate people/warnings/progress and the
marker-link report (exact-GUID auto-links, duplicates never linked,
unmatched listed; linking off counts markers only) without changing
the current tree. Confirm installs full or overlay and, when linking
is on, reconciles the DNA base by exact DNA Markers GUID. Cancel
discards. Overlay with no current tree and non-GEDCOM files are blocked
at preview. API: GET /api/tree/import/options,
POST /api/tree/import/preview (multipart),
POST /api/tree/import/{id}/confirm|cancel. Legacy direct
POST /api/tree/import remains.
