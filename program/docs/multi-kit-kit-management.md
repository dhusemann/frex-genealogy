# Multi-kit, kit management, manager vs owner (2026-12-28)

## Multi-kit person linking
One person may hold several tested kits across Ancestry / MyHeritage /
FTDNA / 23andMe / GEDmatch. Kits stay GUID-keyed, never merged.
Link requires explicit confirmation OR cMs near-identical (within
max(3 cM, 3%), segments within 1) across at least 2 of the SAME
counterpart kits with none disagreeing. Name alone never links.
Direct ~3,400 cM between kits = duplicate OR identical-twin warning,
explicit confirmation required. Cousin-level direct match blocks.
Primary kit is explicit choice; reconstructed virtual kit is separate,
never primary, never tested. Tree builder groups by person (one
placement per person); cross-service observations retained, not averaged.
Cypher: (Person)-[:TESTED_BY {service,isPrimary,linkBasis}]->(Kit),
(Person)-[:HAS_RECONSTRUCTED_KIT]->(Kit).

## Kit management + auto-review
Registry/list per kit: owner/person, service, controlled vs match-only,
primary, status (Active/NeedsReview/Held/Archived), last import/review
dates, audit history. Auto-review queues proposals only: new matches,
cM changes, unplaced, blue unplaced, orange abnormal cM, missing DNA
Markers/citation (controlled kits only; match-only = note/permission),
duplicate/twin warnings, multi-kit link candidates. Idempotent
deterministic ids; approve/hold/dismiss/release-hold with audit.
Approval records intent — it never edits an external site.
UI: Kit management tab. API: GET /api/kits, GET /api/kits/review-queue,
POST .../{id}/approve|hold.

## Manager vs owner
One manager/account holder may support kits for multiple people; one
person may have multiple kits. Manager != owner, never assumed —
assigning support does not change ownership. Permission per kit (or
per person, inherited): Controlled / NotesOnly / ViewOnly.
Markers/citation proposals require Controlled for that manager on
that kit. Cypher: (Manager)-[:MANAGES {permission}]->(Kit).

## Kit import dialog
Kit management tab → "Import kit…" modal. Choices: file
(CSV/GEDCOM/SQLite/raw), format (Auto/Ancestry match CSV/ThruLines/
generic DNA CSV/GEDCOM/Python SQLite/Raw), service, owner/person
(existing or new name), home kit GUID/name, manager (existing or new),
permission Controlled/NotesOnly/ViewOnly, make-primary, duplicate-GUID
policy SkipExisting/RefreshExisting. Preview parses and reports
rows/kits new-vs-existing/duplicate GUIDs/matches/warnings/provenance
without changing the registry; Confirm applies the staged preview once
(registers kits, links owner explicitly, assigns manager support,
primary choice, import audit); Cancel discards it. Duplicate GUIDs
never merge or rename; a kit owned by someone else blocks owner
reassignment. Raw files are inventoried/quarantined, never guessed.
API: GET /api/kits/import/options, POST /api/kits/import/preview
(multipart), POST /api/kits/import/{id}/confirm|cancel.
