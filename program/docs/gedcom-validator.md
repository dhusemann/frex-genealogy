# GEDCOM validator + editor (2026-12-29)

project author asked for a GEDCOM validator, then: "and a gedcom editor so
those can be fixed." Both are streaming (one/two passes over lines,
never the whole file as one string or a full node tree), so the
249 MB / 136,223-person Ancestry export validates in seconds.
Issues/fixes are counted in full; only capped examples per rule are
stored (default 50 in the engine, 5 shown in console). Example
messages never embed raw line text and living names are masked
(name -> "Living", xref shown) in every surface.

## Console

```
dotnet run --project src/Genealogy.Console -- validate <file.ged|.gdz|.zip> [--json out.json] [--no-dates] [--no-duplicates] [--no-tags] [--no-pointers] [--no-structure] [--examples 5]
dotnet run --project src/Genealogy.Console -- fix <in.ged|.gdz|.zip> <out.ged|.gdz> [--dry-run] [--strip-tag _APID] [--no-dates] [--no-reciprocity] [--no-split]
```

`validate` prints grouped counts + first examples and exits non-zero
when errors exist. `fix` validates before, applies (or dry-runs)
the fixes, re-validates the output, and prints before/after counts.
The output must be a new file — the original is never overwritten
(same path is refused).

## Web UI

`dotnet run --project src/Genealogy.Api` -> http://localhost:5000 ->
**Validate & fix GEDCOM** tab: upload (.ged/.gdz/.zip), grouped
report, fix-rule checkboxes, dry-run counts with before/after,
download `fixed.ged` (or `fixed.gdz` with media preserved when the
upload was .gdz). GEDCOM import and kit import dialogs also accept
.gdz/.zip.
Endpoints: `POST /api/gedcom/validate`, `POST /api/gedcom/fix`
(multipart, field `file`; fix fields mirror the checkboxes plus
`stripTags` comma list and `download=true`).

## Validator rules

- **Structure** (`STR-*`): malformed lines, level jumps >1, missing
  HEAD/TRLR, lines >255 chars (5.5.1), CONT/CONC with no parent,
  CONC in GEDCOM 7.0, invalid xref/pointer format, duplicate xref
  definitions, records after TRLR, blank lines, trailing spaces,
  control/replacement characters.
- **Tags** (`TAG-*`): unknown/nonstandard tags for the declared
  version (full 5.5.1 set; full 7.0 set verified against the
  official maximal70.ged — LDS ordinances ANCI/BAPL/CONL/DESI/
  ENDL/INIL/SLGC/SLGS/TEMP, crop geometry CROP/TOP/LEFT/HEIGHT/
  WIDTH, DEST), custom underscore tags
  as Info grouped by tag with counts (`_APID` etc. — proprietary
  tags are reported, never silently treated as standard facts),
  common invalid parent contexts (HUSB/WIFE/CHIL outside FAM,
  FAMC/FAMS/SEX outside INDI, NAME outside INDI/SUBM/HEAD).
- **Pointers** (`PTR-*`): unresolved `@xref@` references (GEDCOM 7
  `@VOID@` empty pointers are never unresolved/reciprocity);
  FAMC/FAMS/CHIL/HUSB/WIFE reciprocity mismatches both directions.
- **Dates** (`DATE-*`): unparseable DATE values; death before
  birth; birth after mother's death; birth >9 months after
  father's death; marriage before age 12 / after death; parent
  younger than 12 or mother older than 60 at a child's birth.
  Plausibility checks only fire on precise, non-approximate dates
  (ABT/BET/range dates are skipped, never guessed).
- **Duplicates** (`DUP-*`): exact name+birth+death groups (a review
  item — same-named relatives/twins can be legitimate); DNA
  Markers GUID duplicates on the same person vs across people
  (judged on `_DNA` own-kit GUIDs; kit-owner GUIDs quoted in
  DNA Markers notes are counted in stats, not flagged).
  Stats always report DNA Markers events, GUIDs, unique GUIDs and
  `_DNA` GUIDs as separate measures — an export count is what the
  export preserved, not the tree total.
- **Header** (`HDR-*`): GEDC/VERS, CHAR (5.5.1 only), SOUR
  (pre-7 only — optional in 7.0, minimal70.ged has none).
- GEDCOM 7 specifics: no 255-char limit, CONC flagged, extension-
  calendar DATEs (`FRENCH_R`, `_CALENDAR` tokens) reported as
  `DATE-EXTENSION` Info and skipped by plausibility, open-ended
  `FROM`/`TO` periods parse, standard context rules do not apply
  inside custom (`_USER`, `_PARTY`) records.

Each group toggles via `GedcomValidationOptions`
(Structure/Tags/Pointers/Dates/Duplicates/Header).

## Editor fixes

Each fix rule toggles via `GedcomFixOptions`; dry-run reports
grouped counts before anything is written.

- `FIX-TRAILING-SPACE`, `FIX-BLANK-LINE`, line endings normalized
  to `\n`, UTF-8 without BOM.
- `FIX-SPLIT-LONG-LINE`: lines >255 split with CONC (5.5.1 only;
  never in 7.0, where CONC is invalid and lines are unlimited).
- `FIX-LEVEL-JUMP`: level clamped to previous+1 where unambiguous.
- `FIX-ADD-TRLR`: missing trailer added.
- `FIX-DUPLICATE-RECORD`: duplicate xref record removed **only
  when identical** to the first (after trailing-space trim);
  differing duplicates are `FIX-DUPLICATE-RECORD-KEPT` — reported,
  never guessed.
- `FIX-DATE-FORMAT`: parseable DATE values normalized to GEDCOM
  standard (`1967-12-05` / `Dec 5, 1967` -> `5 DEC 1967`;
  `5 DEC 1967` stays; ABT/BET prefixes preserved).
- `FIX-INVALID-CHAR`: control/replacement characters stripped.
- `FIX-STRIP-TAG`: opt-in removal of named tags with subtrees
  (e.g. `--strip-tag _APID`), count previewed in dry run.
- `FIX-RECIPROCITY`: missing FAMC/FAMS/CHIL back-links added.
  A FAMS whose family has no HUSB/WIFE slot for the person is
  `FIX-RECIPROCITY-UNFIXED` — the role is not guessed.

## Containers: GEDZIP (.gdz) and zip-wrapped .ged

`GedcomContainer` (Parsing) opens plain .ged, .gdz GEDZIP
(`gedcom.ged` entry + media), and Ancestry-style plain zip holding
a single .ged, detected by extension or PK magic (uploads saved
under a .ged temp name still unwrap). Validate, fix, GEDCOM
import, kit import and the tree loader all read through it.
`fix in.gdz out.gdz` writes a new GEDZIP: fixed `gedcom.ged`
entry plus every media/other entry copied byte-for-byte.
Multiple .ged entries with no `gedcom.ged` is an error, not a guess.

Verified 2026-12-29 against official FamilySearch samples:
maximal70.ged/.gdz 0 errors/0 warnings/17 info (14 custom tags +
3 extension dates), minimal70.ged/.gdz, maximal70-tree1/tree2
all 0/0/0, extensions.ged 0/0/15. A real public 7.0 tree
(1,086 people) gave 0 errors, 1 warning (29 FEB in a non-leap
year — their data), 548 trailing-space info; fix dry-run 557.

## Gaps

- No GEDCOM 7 writer; fixes preserve the input version's shape.
- Date plausibility uses first BIRT/DEAT/MARR only.
- Tag-context rules cover common cases, not the full grammar.
- Duplicate-person detection is exact name+birth+death only.
- ANSEL/UTF-16 input is read as UTF-8 with BOM detection; a
  mis-encoded file surfaces as invalid-character warnings.
