# Modernized TMG-style interface — design

Project author direction (2026-12-28): The Master Genealogist (TMG)
person/tag/flag/witness/citation model, modernized — not a
1990s clone. TMG is discontinued; style inspiration only, no
copied assets, icons, or code.

## Implemented now
- C# model types: `src/Genealogy.Domain/Tmg/TagEvent.cs`
  (tag/event, witnesses/roles, per-tag citations, memo,
  sentence-template override) and `PersonExtras.cs`
  (flags, name variants, research log/to-do, sentence templates).
- Python schema v6 tables: tag_events, tag_witnesses, sources,
  tag_citations, person_flags, name_variants, research_log,
  sentence_templates.
- Reconstructed-kit model/schema/module (see reconstructed-kits.md).

## Designed only (no UI yet)
- Person view centered on one person: header (primary name,
  variants, flags as chips, living/DNA status), tag/event list
  (birth/marriage/death/custom, primary marked, sort date),
  family panel (parents/spouses/children/siblings), citations
  per tag in a side drawer, memo editor, sentence-template
  narrative preview, research log/to-do tab.
- Modern UI: clean layout, global search (Ctrl+K), keyboard
  shortcuts (next/prev person, add tag, add citation), dark
  mode, responsive panels (collapse family/citation drawers),
  DNA match/cluster views integrated as person-view tabs
  (matches, shared matches, clusters, reconstructed kit).
- Reconstructed kit panel in person view: coverage bar,
  segment evidence table (source kit, chr/positions/cM, path,
  confidence, conflicts), always labeled virtual/not tested.

## Not implemented
- No GUI in C# (Api is a scaffold host only); Python Tkinter GUI
  from chat has dashboard/kits/matches/graph tabs but no TMG
  person view yet. No sentence-template renderer, no flag
  editor, no citation editor.
