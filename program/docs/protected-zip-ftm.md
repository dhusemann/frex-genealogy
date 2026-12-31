# Password-protected zip + FTM files (2026-12-30)

Project author: "protected zip ged files like ftm" -> "Add protected zip
+ FTM file support".

## Protected zip

- Detected per entry: traditional **ZipCrypto** and **WinZip AES**
  (128/192/256) via SharpZipLib 1.4.2 (System.IO.Compression
  cannot decrypt). Entry names/sizes/encryption are listable
  without the password; content is not.
- Wired into validate, fix, GEDCOM import dialog, kit import
  dialog, tree loader, vendor import (TMG/FH zip), FTM probe.
- Password handling: held only in a clearable `ZipPassword`
  buffer, never logged, never stored, never in an exception
  message, cleared after use. Console takes `--password-env VAR`
  or `--password-prompt` (masked); a plain `--password` argument
  is **refused** (shell history / process-list leak). Web UI
  password field (`type=password`) appears only when the browser
  detects an encrypted entry (central-directory bit 0) and is
  cleared right after submit.
- Wrong/missing password = clear error, **nothing imported**: the
  GEDCOM entry is fully decrypted (CRC/authentication checked) to
  a delete-on-close temp file before any parsing starts.
- Fix output is always **plain** (never silently re-protected);
  the report/UI/console say so when input was encrypted. Media
  entries are decrypted and preserved in the plain output .gdz.

```
dotnet run --project src/Genealogy.Console -- validate tree.zip --password-env GED_PW
dotnet run --project src/Genealogy.Console -- fix tree.zip fixed.gdz --password-prompt
```

## FTM files

- **.ftmb backup** = zip container: inventory (embedded .ftm tree,
  embedded .ged, media count/bytes, encryption), embedded tree
  probed, embedded GEDCOM importable through normal routes.
- **.ftm tree** = SQLite in modern FTM: opened **read-only +
  immutable** on a temp copy (original never opened writable, no
  -wal/-shm sidecars, pooling off). Probe lists tables/columns/row
  counts and heuristic Person/Family counts from table names.
  No person names/facts are read in the probe, so nothing living
  can leak. Non-SQLite (older/encrypted/SQLCipher) is reported
  honestly as unreadable without FTM.
- Probe is **not** a full import and never claims to be; heuristic
  extraction lives in the vendor reader (docs/vendor-readers.md),
  GEDCOM export from FTM is the fallback.
- UI: Validate tab accepts .ftmb/.ftm, **Probe FTM file** button +
  probe panel; GEDCOM/kit import dialogs accept .ftmb/.ftm
  (embedded .ged imports; bare .ftm preview carries the probe and
  cannot confirm). API: `POST /api/ftm/probe`.

```
dotnet run --project src/Genealogy.Console -- ftm-probe backup.ftmb
dotnet run --project src/Genealogy.Console -- ftm-probe tree.ftm
```

## Gaps

- No re-protecting fix output (by design; re-protect manually).
- Header-encrypted zips (filenames hidden) are not produced by
  common tools; entry listing would fail and is reported as an
  unreadable container.
